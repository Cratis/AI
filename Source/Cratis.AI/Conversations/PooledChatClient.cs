// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.ClientModel;
using System.Net;
using System.Runtime.CompilerServices;
using Anthropic.Exceptions;
using Cratis.AI.Abstractions;
using Cratis.AI.Agents;
using Cratis.AI.Agents.Skills;
using Cratis.AI.Common;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.Capacity;
using Cratis.AI.Providers.Pools;
using Cratis.AI.Providers.Pools.Listing;
using Cratis.AI.Providers.RateLimiting;
using Cratis.AI.Providers.UsageReporting;
using Cratis.AI.Usage;
using Cratis.AI.Usage.Recording;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Cratis.Chronicle.ReadModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ConfiguredAgent = Cratis.AI.Agents.Listing.Agent;

namespace Cratis.AI.Conversations;

/// <summary>
/// An <see cref="IChatClient"/> that resolves, on every call, which provider serves the agent behind a
/// purpose - exactly as <see cref="ProviderAwareLanguageModel"/> does for a completion. An explicit provider
/// is used directly; a pool dispatches to its least-burnt member and moves on to the next when one fails
/// transiently. Every call is bounded by the provider concurrency gate, a 429 parks the provider through
/// the rate-limit cooldown, and tokens spent are recorded as agent usage.
/// </summary>
/// <remarks>
/// A streaming call can only move to another pool member until its first update has arrived; once the
/// vendor has started answering, a failure is surfaced to the caller rather than replayed on another member.
/// Claude Code turns also stop failover after any caller function invocation attempt, even before text
/// arrives and even if the tool failed: its effects may already have occurred.
/// </remarks>
/// <param name="purpose">The purpose - the agent's identity - the client talks as.</param>
/// <param name="readModels">The <see cref="IReadModels"/> the agent, provider and pool are resolved from.</param>
/// <param name="compatibility">Checks that a provider can serve the agent.</param>
/// <param name="providerBurn">The recent burn per provider.</param>
/// <param name="providerUsageLevels">Refreshes every pool member's usage level.</param>
/// <param name="providerCapacities">The headroom each pool member's vendor reports.</param>
/// <param name="recentProviderFailures">The recent-failure memory pool members are ranked by.</param>
/// <param name="providerConcurrencyGate">Bounds concurrent calls to each provider.</param>
/// <param name="chatClientFactory">Builds the vendor client for a chosen provider.</param>
/// <param name="agents">The configured agents, to attribute usage.</param>
/// <param name="agentExecution">Scopes usage recording to the calling agent.</param>
/// <param name="commandPipeline">The <see cref="ICommandPipeline"/> usage is recorded through.</param>
/// <param name="systemExecution">Scopes internal command execution.</param>
/// <param name="requests">The current request context accessor.</param>
/// <param name="rateLimitRecorder">Records a provider's rate limit.</param>
/// <param name="timeProvider">The <see cref="TimeProvider"/> cooldowns are measured against.</param>
/// <param name="providerOptions">The <see cref="AIProviderOptions"/>.</param>
/// <param name="logger">The logger.</param>
/// <param name="explicitRole">The agent to talk as, when the caller owns where the agent is defined - read from the configured agents when <see langword="null"/>.</param>
/// <param name="initiation">The independently scoped work initiator.</param>
public sealed class PooledChatClient(
    LanguageModelPurpose purpose,
    IReadModels readModels,
    IAgentProviderCompatibility compatibility,
    IProviderBurn providerBurn,
    IProviderUsageLevels providerUsageLevels,
    IAIProviderCapacities providerCapacities,
    IRecentProviderFailures recentProviderFailures,
    IProviderConcurrencyGate providerConcurrencyGate,
    IProviderChatClientFactory chatClientFactory,
    IAIAgents agents,
    IAgentExecution agentExecution,
    ICommandPipeline commandPipeline,
    ISystemExecution systemExecution,
    IHttpRequestContextAccessor requests,
    ProviderRateLimitRecorder rateLimitRecorder,
    TimeProvider timeProvider,
    IOptions<AIProviderOptions> providerOptions,
    ILogger logger,
    ConfiguredAgent? explicitRole = null,
    IWorkInitiation? initiation = null) : IChatClient
{
    readonly ProviderMemberAccess _memberAccess = new(readModels, initiation ?? new WorkInitiation());

    /// <inheritdoc/>
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var (role, candidates) = await Resolve(cancellationToken);
        var prompt = WithSkills(messages, role);

        var dispatch = await Dispatch(
            role,
            candidates,
            new ChatCall<ChatResponse>(async (client, model, ct) => await client.GetResponseAsync(prompt, WithModel(options, model), ct)),
            cancellationToken);

        if (dispatch.Outcome != PoolDispatchOutcome.Succeeded)
        {
            throw new AIChatClientUnavailable(purpose, dispatch.Reason);
        }

        var response = dispatch.Value!;
        await RecordUsage(response.ModelId, response.Usage, dispatch.ProviderId);
        return response;
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (role, candidates) = await Resolve(cancellationToken);
        var prompt = WithSkills(messages, role);

        var dispatch = await Dispatch(
            role,
            candidates,
            new ChatCall<StartedStream>(async (client, model, ct) => await StartedStream.Open(client.GetStreamingResponseAsync(prompt, WithModel(options, model), ct), ct), HoldSlot: true),
            cancellationToken);

        if (dispatch.Outcome != PoolDispatchOutcome.Succeeded)
        {
            throw new AIChatClientUnavailable(purpose, dispatch.Reason);
        }

        var stream = dispatch.Value!;
        await using (stream)
        {
            UsageDetails? usage = null;
            string? modelId = null;
            try
            {
                while (stream.Current is { } update)
                {
                    modelId ??= update.ModelId;
                    foreach (var content in update.Contents.OfType<UsageContent>())
                    {
                        usage = content.Details;
                    }

                    yield return update;

                    if (!await AdvanceStream(stream, dispatch.ProviderId, cancellationToken))
                    {
                        break;
                    }
                }
            }
            finally
            {
                stream.Slot?.Dispose();
            }

            await RecordUsage(modelId, usage, dispatch.ProviderId);
        }
    }

    /// <inheritdoc/>
    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    static string? ProviderFailureReason(Exception exception) => exception switch
    {
        AnthropicApiException anthropic => $"Provider request failed (HTTP {(int)anthropic.StatusCode}).",
        ClientResultException { Status: > 0 } clientResult => $"Provider request failed (HTTP {clientResult.Status}).",
        HttpRequestException { StatusCode: { } status } => $"Provider request failed (HTTP {(int)status}).",
        AnthropicException or ClientResultException or HttpRequestException => "Provider request failed.",
        _ => null
    };

    static bool IsTransient(Exception exception) => exception switch
    {
        ClaudeCodeConversationFailed { FunctionInvocationAttempted: true } => false,
        ClientResultException clientResult => IsTransientStatus(clientResult.Status),
        HttpRequestException http => http.StatusCode is null || IsTransientStatus((int)http.StatusCode),
        ClaudeCodeConversationFailed { Kind: ClaudeCodeFailureKind.ServerError } => true,
        TimeoutException => true,
        _ => ProviderRateLimit.IsIndicatedBy(exception.Message)
    };

    // A spent quota is read from the exception's HTTP status and the vendor's own error code where it
    // carries them (402, insufficient_quota, enforced_spend_limit_reached), not only from the words
    // of its message - a gateway's 402 may say nothing a message match would recognize.
    static bool IsQuotaExhausted(Exception exception) => exception switch
    {
        ClaudeCodeConversationFailed { FunctionInvocationAttempted: true } => false,
        ClientResultException clientResult => QuotaExhaustion.IsIndicatedBy(clientResult.Status, null, $"{clientResult.Message} {ResponseBodyOf(clientResult)}"),
        HttpRequestException { StatusCode: { } status } http => QuotaExhaustion.IsIndicatedBy((int)status, null, http.Message),
        _ => QuotaExhaustion.IsIndicatedBy(exception.Message)
    };

    static string ResponseBodyOf(ClientResultException exception)
    {
        try
        {
            return exception.GetRawResponse()?.Content.ToString() ?? string.Empty;
        }
        catch (Exception)
        {
            // Classifying a failure must not become a second failure: an unbuffered, disposed or otherwise
            // unreadable response has no body to read, so the status and message stand alone.
            return string.Empty;
        }
    }

    static bool IsTransientStatus(int status) => status is 0 or (int)HttpStatusCode.TooManyRequests or >= 500;

    static ChatOptions WithModel(ChatOptions? options, ModelName model)
    {
        var result = options?.Clone() ?? new ChatOptions();
        result.ModelId = model.Value;
        return result;
    }

    static IEnumerable<ChatMessage> WithSkills(IEnumerable<ChatMessage> messages, ConfiguredAgent? role)
    {
        var skills = AgentSkillPrompt.For(role?.Skills);
        return skills.Length == 0 ? messages : [new ChatMessage(ChatRole.System, skills), .. messages];
    }

    async Task<(ConfiguredAgent? Role, IReadOnlyList<AIProviderId> Direct)> Resolve(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var role = explicitRole ?? await ConfiguredAgent.For(readModels, purpose);
        var hasProvider = role?.ProviderId is { } providerId && !providerId.Equals(AIProviderId.NotSet);
        return (role, hasProvider ? [role!.ProviderId!] : []);
    }

    async Task<ChatDispatch<T>> Dispatch<T>(
        ConfiguredAgent? role,
        IReadOnlyList<AIProviderId> direct,
        ChatCall<T> call,
        CancellationToken cancellationToken)
    {
        var tier = role?.Tier ?? ModelTier.Balanced;
        var hasPool = role?.PoolId is { } poolId && !poolId.Equals(AIProviderPoolId.NotSet);
        var servedBy = AIProviderId.NotSet;
        var reason = $"The {purpose.Value} agent has no AI provider or pool configured. Configure one in Settings under Agents.";

        var dispatch = hasPool ? await DispatchPool(role!, call, cancellationToken) : null;
        if (dispatch?.Outcome is PoolDispatchOutcome.Succeeded or PoolDispatchOutcome.Stopped) return dispatch;
        if (dispatch is not null) reason = dispatch.Reason;

        foreach (var providerId in direct)
        {
            var attempt = await Attempt(providerId, tier, call, cancellationToken);
            if (attempt.Outcome == PoolAttemptOutcome.Succeeded)
            {
                return new(PoolDispatchOutcome.Succeeded, attempt.Value.Value, attempt.Value.Provider, string.Empty);
            }

            reason = attempt.Reason;
        }

        return new(PoolDispatchOutcome.Exhausted, default, servedBy, reason);
    }

    async Task<ChatDispatch<T>?> DispatchPool<T>(ConfiguredAgent role, ChatCall<T> call, CancellationToken cancellationToken)
    {
        var pool = await readModels.GetInstanceById<AIProviderPool>((EventSourceId)role.PoolId!);
        var members = pool?.Members?.ToList();
        if (members is not { Count: > 0 }) return null;

        var burn = await providerBurn.TrailingWeek(cancellationToken);
        var usageLevels = await providerUsageLevels.RefreshMany([.. members.Select(member => member.ProviderId)], cancellationToken);
        var capacities = await CapacitiesOf(members, cancellationToken);
        var selection = new PoolSelectionData(
            burn.Tokens,
            burn.Sessions,
            recentProviderFailures.CountsSince(providerOptions.Value.RecentFailureWindow),
            usageLevels.Where(pair => pair.Value.RemainingCapacity is not null).ToDictionary(pair => pair.Key, pair => pair.Value.RemainingCapacity!.Value))
        {
            HeadroomByProvider = capacities.ToDictionary(pair => pair.Key, pair => pair.Value.Headroom)
        };

        var dispatch = await PoolDispatcher.Dispatch(
            members,
            selection,
            recentProviderFailures,
            $"No member of pool {role.PoolId} could serve this chat",
            async (member, ct) => capacities.TryGetValue(member.ProviderId, out var capacity) && !capacity.CanStartWork
                ? PoolAttempt<(T Value, AIProviderId Provider)>.Skipped($"AI provider {member.ProviderId} cannot start work: it {capacity.Explain()}")
                : await Attempt(member.ProviderId, role.Tier, call, ct),
            cancellationToken);

        return dispatch.Outcome == PoolDispatchOutcome.Succeeded
            ? new(PoolDispatchOutcome.Succeeded, dispatch.Value.Value, dispatch.Value.Provider, string.Empty)
            : new(dispatch.Outcome, default, AIProviderId.NotSet, dispatch.Reason);
    }

    async Task<IReadOnlyDictionary<AIProviderId, AIProviderCapacity>> CapacitiesOf(IReadOnlyCollection<AIProviderPoolMember> members, CancellationToken cancellationToken)
    {
        try
        {
            return await providerCapacities.ForMany([.. members.Select(member => member.ProviderId)], cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Not knowing must not block work: without capacities every member is admitted as fully available.
            logger.CouldNotReadChatPoolCapacity(exception, purpose);
            return new Dictionary<AIProviderId, AIProviderCapacity>();
        }
    }

    async Task<PoolAttempt<(T Value, AIProviderId Provider)>> Attempt<T>(
        AIProviderId providerId,
        ModelTier tier,
        ChatCall<T> call,
        CancellationToken cancellationToken)
    {
        var provider = await readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)providerId);
        if (provider is null)
        {
            logger.ChatProviderNotConfigured(providerId, purpose);
            return PoolAttempt<(T, AIProviderId)>.Skipped($"AI provider {providerId} is not configured");
        }

        if (!await _memberAccess.IsAllowed(providerId))
        {
            return PoolAttempt<(T, AIProviderId)>.Skipped($"AI provider {providerId} is not available to the work initiator");
        }

        if (!compatibility.Supports(purpose, provider.Type))
        {
            logger.ChatProviderDoesNotSatisfyAgent(providerId, provider.Type, purpose);
            return PoolAttempt<(T, AIProviderId)>.Skipped($"AI provider {providerId} cannot serve the {purpose.Value} agent");
        }

        var resolution = TierModelResolution.Explain(provider, tier);
        if (resolution.Source == TierModelSource.Unsatisfied)
        {
            logger.NoModelResolvedForTier(providerId, provider.Type, tier, resolution.Reason);
            return PoolAttempt<(T, AIProviderId)>.Skipped(resolution.Reason);
        }

        return await AttemptResolved(new(providerId, provider, resolution.Model), call, cancellationToken);
    }

    async Task<PoolAttempt<(T Value, AIProviderId Provider)>> AttemptResolved<T>(
        ResolvedChatProvider resolved, ChatCall<T> call, CancellationToken cancellationToken)
    {
        var (providerId, provider, model) = resolved;
        if (!chatClientFactory.CanServe(provider, model))
        {
            logger.ChatProviderCannotServe(providerId, provider.Type, purpose);
            return PoolAttempt<(T, AIProviderId)>.Skipped($"AI provider {providerId} has no usable model for the {purpose.Value} agent");
        }

        if (provider.RateLimitedUntil > timeProvider.GetUtcNow())
        {
            logger.ChatProviderRateLimited(providerId, provider.RateLimitedUntil);
            return PoolAttempt<(T, AIProviderId)>.Skipped($"AI provider {providerId} is paused until {provider.RateLimitedUntil.UtcDateTime:yyyy-MM-dd HH:mm} UTC because its vendor turned work away over its usage limit (it is tried again then; replacing its credential or clearing the pause in Settings > AI tries it at once)");
        }

        var slot = await providerConcurrencyGate.TryEnter(providerId, cancellationToken);
        if (slot is null)
        {
            logger.ChatProviderConcurrencyLimitTimedOut(providerId);
            return PoolAttempt<(T, AIProviderId)>.Skipped($"AI provider {providerId} is saturated");
        }

        return await AttemptWithSlot(resolved, call, slot, cancellationToken);
    }

    async Task<PoolAttempt<(T Value, AIProviderId Provider)>> AttemptWithSlot<T>(
        ResolvedChatProvider resolved, ChatCall<T> call, IDisposable slot, CancellationToken cancellationToken)
    {
        var (providerId, provider, model) = resolved;
        var transferred = false;
        try
        {
            if (!await _memberAccess.IsAllowed(providerId))
            {
                return PoolAttempt<(T, AIProviderId)>.Skipped($"AI provider {providerId} is not available to the work initiator");
            }

            var client = await chatClientFactory.Create(provider, model);
            if (client is null)
            {
                return PoolAttempt<(T, AIProviderId)>.Skipped($"AI provider {providerId} has no conversational client");
            }

            // InvokeChat owns cleanup from here, including transfer to a live stream.
            transferred = true;
            return await InvokeChat(resolved, call, (client, slot), cancellationToken);
        }
        finally
        {
            if (!transferred) slot.Dispose();
        }
    }

    async Task<PoolAttempt<(T Value, AIProviderId Provider)>> InvokeChat<T>(
        ResolvedChatProvider resolved, ChatCall<T> call, (IChatClient Client, IDisposable Slot) resources, CancellationToken cancellationToken)
    {
        var (providerId, provider, model) = resolved;
        var client = resources.Client;
        var slot = resources.Slot;
        var keepSlot = false;
        try
        {
            var value = await call.Invoke(client, model, cancellationToken);
            if (value is StartedStream stream)
            {
                // The stream owns the client and the slot from here - released when it ends.
                stream.Own(client, call.HoldSlot ? slot : null);
                keepSlot = call.HoldSlot;
                if (!call.HoldSlot)
                {
                    slot.Dispose();
                }

                client = null;
                slot = null;
            }

            return PoolAttempt<(T, AIProviderId)>.Succeeded((value, providerId));
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return await FailedAttempt<T>(exception, provider, model);
        }
        finally
        {
            if (!keepSlot)
            {
                slot?.Dispose();
            }

            client?.Dispose();
        }
    }

    async Task<PoolAttempt<(T, AIProviderId)>> FailedAttempt<T>(Exception exception, ConfiguredAIProvider provider, ModelName model)
    {
        var providerId = provider.Id;
        var providerFailure = ProviderFailureReason(exception);
        if (providerFailure is null)
        {
            logger.ChatCallFailed(exception, providerId, purpose);
        }
        else
        {
            logger.ChatProviderRequestFailed(providerId, purpose, providerFailure);
        }

        // Vendor text can still guide quota and cooldown decisions, but never becomes a diagnostic.
        var reason = $"AI provider {providerId} ({provider.Type}, model {model.Value}): {providerFailure ?? exception.Message}";

        // A spent quota moves the same messages and options on to the next member and parks this
        // provider until it resets - unless a Claude Code turn may already have run a tool, where
        // replaying the turn elsewhere could repeat its effects.
        if (IsQuotaExhausted(exception))
        {
            await rateLimitRecorder.Record(providerId, exception.Message);
            return PoolAttempt<(T, AIProviderId)>.QuotaExhausted(reason);
        }

        // This provider's own credential, plan or model was refused: another member of the pool may well
        // still serve the call, so move on - the reason is kept for when none can.
        if (exception is ClaudeCodeConversationFailed { FunctionInvocationAttempted: false, Kind: ClaudeCodeFailureKind.Authentication or ClaudeCodeFailureKind.Billing or ClaudeCodeFailureKind.InvalidRequest })
        {
            return PoolAttempt<(T, AIProviderId)>.Rejected(default, reason);
        }

        if (!IsTransient(exception))
        {
            return PoolAttempt<(T, AIProviderId)>.PermanentFailure(default, reason);
        }

        if (ProviderRateLimit.IsIndicatedBy(exception.Message) || exception is ClientResultException { Status: (int)HttpStatusCode.TooManyRequests })
        {
            await rateLimitRecorder.Record(providerId, exception.Message);
        }

        return PoolAttempt<(T, AIProviderId)>.TransientFailure(reason);
    }

    async Task<bool> AdvanceStream(StartedStream stream, AIProviderId providerId, CancellationToken cancellationToken)
    {
        try
        {
            return await stream.MoveNext(cancellationToken);
        }
        catch (Exception exception) when (ProviderFailureReason(exception) is { } reason)
        {
            logger.ChatProviderRequestFailed(providerId, purpose, reason);
            throw new AIChatClientUnavailable(purpose, reason);
        }
    }

    async Task RecordUsage(string? modelId, UsageDetails? usage, AIProviderId providerId)
    {
        if (usage is null)
        {
            return;
        }

        try
        {
            var agent = agents.FindByPurpose(purpose);
            using var scope = agentExecution.As(purpose);
            var command = new RecordAgentSessionUsageWithCapacity(
                AgentSessionId.New(),
                agent?.Id ?? AgentId.NotSet,
                modelId is null ? ModelName.NotSet : new ModelName(modelId),
                purpose,
                providerId,
                InputTokens: usage.InputTokenCount is { } input ? new InputTokens(input) : null,
                OutputTokens: usage.OutputTokenCount is { } output ? new OutputTokens(output) : null,
                CachedTokens: usage.CachedInputTokenCount is { } cached ? new CachedTokens(cached) : null);
            using var systemScope = AIInternalExecution.Begin(systemExecution, requests);
            await commandPipeline.ExecuteAndReport(command, logger);
        }
        catch (Exception exception)
        {
            // Losing a usage record is not worth failing the caller's chat over.
            logger.CouldNotRecordChatUsage(exception, purpose);
        }
    }

    sealed record ResolvedChatProvider(AIProviderId Id, ConfiguredAIProvider Provider, ModelName Model);

    sealed record ChatCall<T>(Func<IChatClient, ModelName, CancellationToken, Task<T>> Invoke, bool HoldSlot = false);

    sealed record ChatDispatch<T>(PoolDispatchOutcome Outcome, T? Value, AIProviderId ProviderId, string Reason);

    sealed class StartedStream : IAsyncDisposable
    {
        IAsyncEnumerator<ChatResponseUpdate>? _enumerator;
        IChatClient? _client;

        public ChatResponseUpdate? Current { get; private set; }

        public IDisposable? Slot { get; private set; }

        public static async Task<StartedStream> Open(IAsyncEnumerable<ChatResponseUpdate> updates, CancellationToken cancellationToken)
        {
            var stream = new StartedStream { _enumerator = updates.GetAsyncEnumerator(cancellationToken) };
            try
            {
                await stream.MoveNext(cancellationToken);
                return stream;
            }
            catch
            {
                await stream.DisposeAsync();
                throw;
            }
        }

        public void Own(IChatClient client, IDisposable? slot)
        {
            _client = client;
            Slot = slot;
        }

        public async Task<bool> MoveNext(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_enumerator is not null && await _enumerator.MoveNextAsync())
            {
                Current = _enumerator.Current;
                return true;
            }

            Current = null;
            return false;
        }

        public async ValueTask DisposeAsync()
        {
            if (_enumerator is not null)
            {
                await _enumerator.DisposeAsync();
                _enumerator = null;
            }

            Slot?.Dispose();
            Slot = null;
            _client?.Dispose();
            _client = null;
        }
    }
}

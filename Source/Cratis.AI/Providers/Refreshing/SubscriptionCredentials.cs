// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Abstractions;
using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.OpenAI;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Providers.Refreshing;

/// <summary>
/// Keeps a provider's rotating subscription credential current, and records every rotation.
/// </summary>
public interface ISubscriptionCredentials
{
    /// <summary>
    /// Returns the credential a unit of work should actually be dispatched with, refreshing and
    /// recording a rotation first when the stored one is close to expiring.
    /// </summary>
    /// <param name="provider">The provider the credential belongs to.</param>
    /// <param name="revealed">The stored credential, already revealed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The credential to dispatch with, or <see langword="null"/> when there is no usable one.</returns>
    Task<AIProviderApiKey?> EnsureCurrent(AIProviderId provider, AIProviderApiKey revealed, CancellationToken cancellationToken = default);
}

/// <summary>
/// The default <see cref="ISubscriptionCredentials"/>.
/// <para>
/// Direct refreshes a ChatGPT subscription centrally, rather than letting each worker container
/// do it, because OpenAI rotates the refresh token on every exchange and retires the one that was
/// spent. A credential handed to two containers therefore cannot survive both of them refreshing,
/// and a container that refreshes and then exits takes the only live credential with it. Doing it
/// here - once, before dispatch, with the result recorded - keeps exactly one live lineage, owned by
/// the one component that can persist it.
/// </para>
/// <para>
/// A Claude sign-in is kept current the same way. Anthropic rotates its refresh token too, and a
/// worker is only ever given the access token, so the sign-in is refreshed while its access token
/// still has <see cref="ClaudeSubscriptionCredential.MinimumRemainingLifetime"/> to run.
/// </para>
/// <para>
/// Anything that is not a subscription credential passes straight through untouched: an API key does
/// not expire and has nothing to rotate.
/// </para>
/// </summary>
public class SubscriptionCredentials : ISubscriptionCredentials, IDisposable
{
    // Serializes exchanges and pending-token recovery in this process.
    readonly SemaphoreSlim _gate = new(1, 1);
    readonly IOpenAISubscriptionTokens _tokens;
    readonly IClaudeSubscriptionTokens? _claude;
    readonly IHttpRequestContextAccessor? _requests;
    readonly SubscriptionRotation? _rotation;
    readonly IAIAlerts _alerts;
    readonly IOptions<AIProviderOptions> _options;
    readonly ILogger<SubscriptionCredentials> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionCredentials"/> class.
    /// </summary>
    /// <param name="tokens">Performs the exchange against OpenAI's token endpoint.</param>
    /// <param name="commandPipeline">Retained for compatibility; rotations no longer use the public command path.</param>
    /// <param name="systemExecution">Retained for compatibility.</param>
    /// <param name="requests">The current request context accessor.</param>
    /// <param name="alerts">Where a credential failure that stops all work is reported.</param>
    /// <param name="options">Where the refresh margin is read from.</param>
    /// <param name="logger">The logger.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "IDE0290:Use primary constructor", Justification = "The shipped constructor has compatibility parameters that are no longer used.")]
    public SubscriptionCredentials(
        IOpenAISubscriptionTokens tokens,
        ICommandPipeline commandPipeline,
        ISystemExecution systemExecution,
        IHttpRequestContextAccessor requests,
        IAIAlerts alerts,
        IOptions<AIProviderOptions> options,
        ILogger<SubscriptionCredentials> logger)
        : this(tokens, alerts, options, logger)
    {
        _ = commandPipeline;
        _ = systemExecution;
        _requests = requests;
    }

    /// <summary>Initializes subscription refresh for both request and background dispatch.</summary>
    /// <param name="rotation">The revision-aware persistence path.</param>
    /// <param name="tokens">Performs the exchange against OpenAI's token endpoint.</param>
    /// <param name="alerts">Where a credential failure that stops all work is reported.</param>
    /// <param name="options">Where the refresh margin is read from.</param>
    /// <param name="logger">The logger.</param>
    internal SubscriptionCredentials(
        SubscriptionRotation rotation,
        IOpenAISubscriptionTokens tokens,
        IAIAlerts alerts,
        IOptions<AIProviderOptions> options,
        ILogger<SubscriptionCredentials> logger)
        : this(tokens, alerts, options, logger) => _rotation = rotation;

    /// <summary>Initializes subscription refresh for both request and background dispatch, for every vendor.</summary>
    /// <param name="rotation">The revision-aware persistence path.</param>
    /// <param name="tokens">Performs the exchange against OpenAI's token endpoint.</param>
    /// <param name="claude">Performs the exchange against Anthropic's token endpoint.</param>
    /// <param name="alerts">Where a credential failure that stops all work is reported.</param>
    /// <param name="options">Where the refresh margin is read from.</param>
    /// <param name="logger">The logger.</param>
    internal SubscriptionCredentials(
        SubscriptionRotation rotation,
        IOpenAISubscriptionTokens tokens,
        IClaudeSubscriptionTokens claude,
        IAIAlerts alerts,
        IOptions<AIProviderOptions> options,
        ILogger<SubscriptionCredentials> logger)
        : this(rotation, tokens, alerts, options, logger) => _claude = claude;

    SubscriptionCredentials(
        IOpenAISubscriptionTokens tokens,
        IAIAlerts alerts,
        IOptions<AIProviderOptions> options,
        ILogger<SubscriptionCredentials> logger)
    {
        _tokens = tokens;
        _alerts = alerts;
        _options = options;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<AIProviderApiKey?> EnsureCurrent(AIProviderId provider, AIProviderApiKey revealed, CancellationToken cancellationToken = default)
    {
        if (!OpenAICredential.IsSubscriptionCredential(revealed))
        {
            return revealed;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await RefreshUnderGate(provider, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _gate.Dispose();
        GC.SuppressFinalize(this);
    }

    // Preserve request-based resolution for the compatibility constructor only.
    SubscriptionRotation ResolveRotation() => _rotation ?? _requests?.Current?.RequestServices.GetService<SubscriptionRotation>()
        ?? throw new InvalidOperationException("Subscription rotation is not configured. Register AddCratisAI and resolve ISubscriptionCredentials from the host.");

    async Task<AIProviderApiKey?> RefreshUnderGate(AIProviderId provider, CancellationToken cancellationToken)
    {
        var attempt = await ResolveRotation().Load(provider);
        if (attempt?.Current is not { } current || current == AIProviderApiKey.NotSet)
        {
            return null;
        }

        if (await attempt.Recover() is { } replacement)
        {
            return await Record(provider, attempt, replacement);
        }

        if (!OpenAICredential.IsSubscriptionCredential(current))
        {
            return current;
        }

        if (attempt.Type == AIProviderType.Anthropic)
        {
            return await RefreshClaudeUnderGate(provider, attempt, current, cancellationToken);
        }

        var credential = OpenAISubscriptionCredential.TryParse(current);
        if (credential is null)
        {
            _logger.SubscriptionCredentialUnusable(provider);
            var unreadable = $"Provider {provider} holds a subscription credential that could not be parsed, so no work can be dispatched on it. " +
                "Sign in again and reconfigure the provider in Settings under AI.";
            await Alert(provider, "A subscription credential cannot be read", unreadable);
            return null;
        }

        if (!credential.NeedsRefresh(_options.Value.SubscriptionRefreshMargin, DateTimeOffset.UtcNow))
        {
            return current;
        }

        _logger.RefreshingSubscriptionCredential(provider, credential.ExpiresAt);
        var refreshed = _tokens is OpenAISubscriptionTokens { Egress: not null } builtIn
            ? await builtIn.RefreshFor(provider, credential, cancellationToken)
            : await _tokens.Refresh(credential, cancellationToken);
        if (refreshed is null)
        {
            // The exchange already logged why. Answering null leaves the work scheduled rather
            // than launching a container that cannot authenticate.
            //
            // It also raises an alert, because this is the failure that ends a subscription and
            // it happens where nobody is looking - in a scheduling pass, on a cluster running by
            // itself. A log line would leave the queue quietly not moving, which is precisely the
            // shape of failure this whole path was built to avoid.
            var refused = $"OpenAI refused to refresh the subscription credential for provider {provider}, so no work can be dispatched on it. " +
                "The stored credential has most likely been retired - signing in again elsewhere does that - and the provider needs a newly minted one from Settings under AI.";
            await Alert(provider, "A subscription credential could not be refreshed", refused);
            return null;
        }

        return await Record(provider, attempt, refreshed.ToApiKey());
    }

    async Task<AIProviderApiKey?> Record(AIProviderId provider, SubscriptionRotationAttempt attempt, AIProviderApiKey replacement)
    {
        try
        {
            if (!await attempt.Record(replacement))
            {
                return null;
            }

            _logger.RefreshedSubscriptionCredential(
                provider,
                ClaudeSubscriptionCredential.TryParse(replacement)?.ExpiresAt ?? OpenAISubscriptionCredential.TryParse(replacement)!.ExpiresAt);
            return replacement;
        }
        catch (Exception)
        {
            // The replacement remains protected for retry. Never log a credential or a storage error
            // that might include it.
            return null;
        }
    }

    async Task<AIProviderApiKey?> RefreshClaudeUnderGate(AIProviderId provider, SubscriptionRotationAttempt attempt, AIProviderApiKey current, CancellationToken cancellationToken)
    {
        var credential = ClaudeSubscriptionCredential.TryParse(current);
        if (credential is null)
        {
            _logger.SubscriptionCredentialUnusable(provider);
            await Alert(
                provider,
                "A subscription credential cannot be read",
                $"Provider {provider} holds a Claude sign-in that could not be parsed, so no work can be dispatched on it. Sign in with Claude again in Settings under AI.");
            return null;
        }

        if (!credential.NeedsRefresh(_options.Value.SubscriptionRefreshMargin, DateTimeOffset.UtcNow))
        {
            return current;
        }

        _logger.RefreshingSubscriptionCredential(provider, credential.ExpiresAt);
        var claude = _claude ?? _requests?.Current?.RequestServices.GetService<IClaudeSubscriptionTokens>()
            ?? throw new InvalidOperationException("Claude sign-in refresh is not configured. Register AddCratisAI and resolve ISubscriptionCredentials from the host.");
        var refreshed = await claude.Refresh(credential, cancellationToken);
        if (refreshed is null)
        {
            // A sign-in that can no longer be refreshed ends every worker session and completion on
            // the provider, in a background pass nobody is watching - so it alerts, like ChatGPT.
            var detail = $"Anthropic refused to refresh the Claude sign-in for provider {provider}, so no work can be dispatched on it once its access token runs out. " +
                "The sign-in has most likely been revoked or replaced - sign in with Claude again in Settings under AI.";
            await Alert(provider, "A subscription credential could not be refreshed", detail);
            return null;
        }

        return await Record(provider, attempt, refreshed.ToApiKey());
    }

    /// <summary>
    /// Raises an alert against the provider, naming it in the detail so an operator reading the
    /// alert knows which provider stopped without going looking.
    /// </summary>
    /// <param name="provider">The provider the condition is about.</param>
    /// <param name="title">The one-line headline.</param>
    /// <param name="detail">What it means and what to do about it.</param>
    /// <returns>Awaitable task.</returns>
    Task Alert(AIProviderId provider, string title, string detail) =>
        _alerts.Raise(new AIAlert(title, $"{detail} (provider {provider})", AIAlertSeverity.Error));
}

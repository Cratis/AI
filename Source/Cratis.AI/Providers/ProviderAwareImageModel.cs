// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Common;
using Cratis.AI.Images;
using Cratis.AI.LanguageModels;
using Cratis.AI.Providers.Capacity;
using Cratis.AI.Providers.Pools;
using Cratis.AI.Providers.Pools.Listing;
using Cratis.AI.Providers.RateLimiting;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Cratis.Monads;
using Cratis.Types;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ConfiguredAgent = Cratis.AI.Agents.Listing.Agent;
using ImageResult = Cratis.Monads.Result<Cratis.AI.Images.GeneratedImages, Cratis.AI.Images.ImageModelFailure>;

namespace Cratis.AI.Providers;

/// <summary>Routes image requests to image-capable models offered by the agent's configured pool or provider.</summary>
/// <param name="providerClients">The discovered provider clients.</param>
/// <param name="readModels">The configured agents, pools and providers.</param>
/// <param name="recentProviderFailures">Recent failures used to rank pool members.</param>
/// <param name="providerConcurrencyGate">The provider concurrency gate.</param>
/// <param name="memberAccess">Checks access to a provider for the work initiator.</param>
/// <param name="providerCapacities">Provider headroom used for rate-limit cooldowns.</param>
/// <param name="commandPipeline">The command pipeline for recording rate limits.</param>
/// <param name="systemExecution">Scopes internal command execution.</param>
/// <param name="requests">The current request context accessor.</param>
/// <param name="timeProvider">The clock used for cooldowns.</param>
/// <param name="options">Provider dispatch timing options.</param>
/// <param name="logger">The logger.</param>
public class ProviderAwareImageModel(
    IInstancesOf<IAIProviderClient> providerClients,
    IReadModels readModels,
    IRecentProviderFailures recentProviderFailures,
    IProviderConcurrencyGate providerConcurrencyGate,
    IProviderMemberAccess memberAccess,
    IAIProviderCapacities providerCapacities,
    ICommandPipeline commandPipeline,
    ISystemExecution systemExecution,
    IHttpRequestContextAccessor requests,
    TimeProvider timeProvider,
    IOptions<AIProviderOptions> options,
    ILogger<ProviderAwareImageModel> logger) : IImageModel
{
    readonly ProviderRateLimitRecorder _rateLimitRecorder = new(providerCapacities, commandPipeline, systemExecution, requests, timeProvider, options, logger);

    /// <inheritdoc/>
    public Task<Result<GeneratedImages, ImageModelFailure>> Generate(string prompt, ImageSize size, int count, LanguageModelPurpose purpose, CancellationToken cancellationToken = default) =>
        Run(new(prompt, size, count, null), purpose, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<GeneratedImages, ImageModelFailure>> Edit(LanguageModelImage image, string prompt, ImageSize size, LanguageModelPurpose purpose, CancellationToken cancellationToken = default) =>
        image is null
            ? Task.FromResult<ImageResult>(ImageModelFailure.InvalidRequest("An image edit requires an input image"))
            : Run(new(prompt, size, 1, image), purpose, cancellationToken);

    static string? FindProblem(ImageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Prompt)) return "An image request requires a prompt";
        if (request.Count is < 1 or > 10) return "An image request must ask for between 1 and 10 images";
        if (request.Size is null || request.Size.Width <= 0 || request.Size.Height <= 0) return "An image size must have positive dimensions";
        if (request.Image is not { } image) return null;
        return ImageFormats.FindEditProblem(image);
    }

    static ImageModelFailure Unserved(LanguageModelPurpose purpose, PoolDispatchResult<ImageResult>? pool, DispatchState state)
    {
        var skips = string.Join("; ", state.SkipReasons);
        if (!state.HasImageCapableProvider) return ImageModelFailure.NoImageProvider($"No image-capable provider could serve {purpose.Value}: {skips}");
        if (state.Throttle is { } throttle) return throttle;
        if (pool is { AnyTransientFailure: true } transient) return ImageModelFailure.Unavailable(transient.Reason);
        if (pool is { QuotaExhaustedProviders.Count: > 0 } quota) return ImageModelFailure.QuotaExhausted(quota.Reason);
        return state.Cooldown ?? ImageModelFailure.Failed($"No provider could serve the image request for {purpose.Value}: {skips}");
    }

    static PoolAttemptOutcome OutcomeFor(ImageModelFailureKind kind) => kind switch
    {
        // A timed-out request may still be completed and billed, so no other member is tried for it.
        ImageModelFailureKind.Refused or ImageModelFailureKind.TimedOut => PoolAttemptOutcome.PermanentFailure,
        ImageModelFailureKind.RateLimited or ImageModelFailureKind.Unavailable => PoolAttemptOutcome.TransientFailure,
        ImageModelFailureKind.QuotaExhausted => PoolAttemptOutcome.QuotaExhausted,
        _ => PoolAttemptOutcome.Rejected,
    };

    async Task<ImageResult> Run(ImageRequest request, LanguageModelPurpose purpose, CancellationToken cancellationToken)
    {
        if (FindProblem(request) is { } problem) return ImageModelFailure.InvalidRequest(problem);
        cancellationToken.ThrowIfCancellationRequested();

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.Value.ImageCompletionTimeout);
        try
        {
            var agent = await ConfiguredAgent.For(readModels, purpose).WaitAsync(deadline.Token);
            return await Dispatch(request, purpose, agent, deadline.Token);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            logger.ImageRequestTimedOut(purpose, options.Value.ImageCompletionTimeout);
            return ImageModelFailure.TimedOut($"The image request did not finish within {options.Value.ImageCompletionTimeout}");
        }
    }

    async Task<ImageResult> Dispatch(ImageRequest request, LanguageModelPurpose purpose, ConfiguredAgent? agent, CancellationToken cancellationToken)
    {
        var poolId = agent?.PoolId ?? AIProviderPoolId.NotSet;
        var providerId = agent?.ProviderId ?? AIProviderId.NotSet;
        if (poolId == AIProviderPoolId.NotSet && providerId == AIProviderId.NotSet)
        {
            logger.AgentHasNoImageProvider(purpose);
            return ImageModelFailure.NoImageProvider($"The {purpose.Value} agent has no AI provider or pool configured. Configure one in Settings under Agents.");
        }

        var state = new DispatchState();
        PoolDispatchResult<ImageResult>? pool = poolId == AIProviderPoolId.NotSet ? null : await DispatchPool(request, poolId, state, cancellationToken);
        if (pool is { Outcome: PoolDispatchOutcome.Succeeded or PoolDispatchOutcome.Stopped } settled) return settled.Value!;
        if (providerId == AIProviderId.NotSet) return Unserved(purpose, pool, state);

        var direct = await Attempt(request, providerId, state, cancellationToken);
        return direct.Outcome == PoolAttemptOutcome.Skipped ? Unserved(purpose, pool, state) : direct.Value!;
    }

    async Task<PoolDispatchResult<ImageResult>> DispatchPool(ImageRequest request, AIProviderPoolId poolId, DispatchState state, CancellationToken cancellationToken)
    {
        var pool = await readModels.GetInstanceById<AIProviderPool>((EventSourceId)poolId).WaitAsync(cancellationToken);
        var members = pool?.Members?.ToList() ?? [];
        if (members.Count == 0)
        {
            logger.ImagePoolHasNoMembers(poolId);
            state.SkipReasons.Add($"pool {poolId} is missing or has no members");
        }

        var selection = PoolSelectionData.Nothing with { RecentFailuresByProvider = recentProviderFailures.CountsSince(options.Value.RecentFailureWindow) };
        return await PoolDispatcher.Dispatch(
            members,
            selection,
            recentProviderFailures,
            $"No member of pool {poolId} could serve this image request",
            (member, ct) => Attempt(request, member.ProviderId, state, ct),
            cancellationToken);
    }

    async Task<PoolAttempt<ImageResult>> Attempt(ImageRequest request, AIProviderId providerId, DispatchState state, CancellationToken cancellationToken)
    {
        var provider = await readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)providerId).WaitAsync(cancellationToken);
        if (provider is null) return Skip(state, providerId, "provider is not configured");
        if (!AIProviderCapabilities.Supports(provider.Type, AIProviderCapability.ImageGeneration)) return Skip(state, providerId, "provider type does not support image generation");
        if (providerClients.FirstOrDefault(candidate => candidate.Type == provider.Type) is not IAIProviderImageGenerationClient client)
        {
            return Skip(state, providerId, "provider has no image generation client");
        }

        if (!ImageModelResolution.For(provider, request.Image is not null).TryGetValue(out var model)) return Skip(state, providerId, "provider has no suitable image model");

        state.HasImageCapableProvider = true;
        return await Send(request, new(provider, model, client), state, cancellationToken);
    }

    async Task<PoolAttempt<ImageResult>> Send(ImageRequest request, ImageTarget target, DispatchState state, CancellationToken cancellationToken)
    {
        var (provider, model, client) = target;
        var providerId = provider.Id;
        if (!await memberAccess.IsAllowed(providerId).WaitAsync(cancellationToken)) return Skip(state, providerId, "provider is not available to the work initiator");
        var cooldown = provider.RateLimitedUntil - timeProvider.GetUtcNow();
        if (cooldown > TimeSpan.Zero)
        {
            const string reason = "provider is cooling down after a rate limit";
            if (state.Cooldown?.RetryAfter is not { } current || cooldown < current)
            {
                state.Cooldown = ImageModelFailure.RateLimited(reason, cooldown) with { IsCoolingDown = true };
            }

            return Skip(state, providerId, reason);
        }

        using var slot = await providerConcurrencyGate.TryEnter(providerId, cancellationToken);
        if (slot is null) return Skip(state, providerId, "provider has no available concurrency slot");
        var result = request.Image is { } image
            ? await client.Edit(new(image, request.Prompt, request.Size, provider, model), cancellationToken)
            : await client.Generate(new(request.Prompt, request.Size, request.Count, provider, model), cancellationToken);
        return await ClassifyAttempt(providerId, result, state);
    }

    async Task<PoolAttempt<ImageResult>> ClassifyAttempt(AIProviderId providerId, ImageResult result, DispatchState state)
    {
        if (result.TryGetResult(out var images)) return PoolAttempt<ImageResult>.Succeeded(images with { Provider = providerId });
        if (!result.TryGetError(out var failure))
        {
            const string reason = "The provider returned no image result";
            return PoolAttempt<ImageResult>.Rejected(ImageModelFailure.Failed(reason), reason);
        }

        if (failure.Kind == ImageModelFailureKind.RateLimited) state.Throttle ??= failure;
        if (failure.Kind is ImageModelFailureKind.RateLimited or ImageModelFailureKind.QuotaExhausted)
        {
            await _rateLimitRecorder.Record(providerId, failure.Reason);
        }

        return new(OutcomeFor(failure.Kind), result, failure.Reason);
    }

    PoolAttempt<ImageResult> Skip(DispatchState state, AIProviderId providerId, string reason)
    {
        logger.ImageProviderSkipped(providerId, reason);
        state.SkipReasons.Add($"{providerId}: {reason}");
        return PoolAttempt<ImageResult>.Skipped(reason);
    }

    sealed record ImageRequest(string Prompt, ImageSize Size, int Count, LanguageModelImage? Image);

    sealed record ImageTarget(ConfiguredAIProvider Provider, ModelName Model, IAIProviderImageGenerationClient Client);

    sealed class DispatchState
    {
        public bool HasImageCapableProvider { get; set; }

        public ImageModelFailure? Throttle { get; set; }

        public ImageModelFailure? Cooldown { get; set; }

        public List<string> SkipReasons { get; } = [];
    }
}

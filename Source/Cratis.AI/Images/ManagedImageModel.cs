// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Abstractions;
using Cratis.AI.Agents;
using Cratis.AI.Common;
using Cratis.AI.LanguageModels;
using Cratis.AI.Usage;
using Cratis.AI.Usage.Recording;
using Cratis.Arc.Authorization;
using Cratis.Arc.Http;
using Cratis.Monads;
using Microsoft.Extensions.Logging;
using ImageResult = Cratis.Monads.Result<Cratis.AI.Images.GeneratedImages, Cratis.AI.Images.ImageModelFailure>;

namespace Cratis.AI.Images;

/// <summary>Retries transient image failures and attributes successful image calls to their purpose.</summary>
/// <param name="inner">The image model that calls the provider.</param>
/// <param name="commandPipeline">The pipeline that records image usage.</param>
/// <param name="systemExecution">Scopes internal command execution.</param>
/// <param name="requests">The current request context accessor.</param>
/// <param name="agents">The agents serving purposes.</param>
/// <param name="agentExecution">Scopes command attribution to the agent serving the purpose.</param>
/// <param name="logger">The logger.</param>
/// <param name="delay">The wait between retry attempts, or the default task delay.</param>
public class ManagedImageModel(
    IImageModel inner,
    ICommandPipeline commandPipeline,
    ISystemExecution systemExecution,
    IHttpRequestContextAccessor requests,
    IAIAgents agents,
    IAgentExecution agentExecution,
    ILogger<ManagedImageModel> logger,
    Func<TimeSpan, CancellationToken, Task>? delay = null) : IImageModel
{
    const int MaxAttempts = 3;
    static readonly TimeSpan[] _backoff = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)];
    readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    /// <inheritdoc/>
    public Task<Result<GeneratedImages, ImageModelFailure>> Generate(string prompt, ImageSize size, int count, LanguageModelPurpose purpose, CancellationToken cancellationToken = default) =>
        Run(purpose, ct => inner.Generate(prompt, size, count, purpose, ct), cancellationToken);

    /// <inheritdoc/>
    public Task<Result<GeneratedImages, ImageModelFailure>> Edit(LanguageModelImage image, string prompt, ImageSize size, LanguageModelPurpose purpose, CancellationToken cancellationToken = default) =>
        Run(purpose, ct => inner.Edit(image, prompt, size, purpose, ct), cancellationToken);

    async Task<ImageResult> Run(LanguageModelPurpose purpose, Func<CancellationToken, Task<ImageResult>> execute, CancellationToken cancellationToken)
    {
        ImageModelFailure? throttle = null;
        for (var attempt = 1; ; attempt++)
        {
            var result = await execute(cancellationToken);
            if (result.TryGetResult(out var images))
            {
                await RecordUsage(purpose, images);
                return result;
            }

            if (!result.TryGetError(out var failure)) return result;

            // The retry did not reach a vendor. Keep the actual response that triggered the pause.
            if (failure.IsCoolingDown) return throttle ?? failure;
            if (!failure.IsTransient || attempt == MaxAttempts) return result;
            if (failure.Kind == ImageModelFailureKind.RateLimited) throttle = failure;

            var wait = failure.RetryAfter ?? _backoff[attempt - 1];
            logger.RetryingImageFailure(purpose, attempt, wait);
            await _delay(wait, cancellationToken);
        }
    }

    async Task RecordUsage(LanguageModelPurpose purpose, GeneratedImages images)
    {
        try
        {
            var agent = agents.FindByPurpose(purpose);
            using var scope = agentExecution.As(purpose);
            var command = new RecordAgentSessionUsageWithCapacity(
                AgentSessionId.New(),
                agent?.Id ?? AgentId.NotSet,
                images.Model,
                purpose,
                images.Provider,
                InputTokens: images.Usage?.InputTokens,
                OutputTokens: images.Usage?.OutputTokens);
            using var systemScope = AIInternalExecution.Begin(systemExecution, requests);
            await commandPipeline.ExecuteAndReport(command, logger);
        }
        catch (Exception exception)
        {
            logger.FailedToRecordImageUsage(exception, purpose);
        }
    }
}

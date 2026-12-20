// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.LanguageModels;
using Cratis.AI.Providers.Pools;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers;

/// <summary>Routing diagnostics for <see cref="ProviderAwareImageModel"/>.</summary>
internal static partial class ProviderAwareImageModelLog
{
    [LoggerMessage(LogLevel.Warning, "Image request for {Purpose} did not finish within {Timeout}")]
    internal static partial void ImageRequestTimedOut(this ILogger logger, LanguageModelPurpose purpose, TimeSpan timeout);

    [LoggerMessage(LogLevel.Warning, "No image provider or pool is configured for {Purpose}")]
    internal static partial void AgentHasNoImageProvider(this ILogger logger, LanguageModelPurpose purpose);

    [LoggerMessage(LogLevel.Warning, "Image pool {PoolId} is missing or has no members")]
    internal static partial void ImagePoolHasNoMembers(this ILogger logger, AIProviderPoolId poolId);

    [LoggerMessage(LogLevel.Debug, "Image provider {ProviderId} skipped: {Reason}")]
    internal static partial void ImageProviderSkipped(this ILogger logger, AIProviderId providerId, string reason);
}

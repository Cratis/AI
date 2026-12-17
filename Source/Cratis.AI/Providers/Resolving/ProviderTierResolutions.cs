// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Common;
using Cratis.AI.Providers.AvailableModels;

namespace Cratis.AI.Providers.Resolving;

/// <summary>
/// Builds the credential-free resolution shared by current and proposed tier queries.
/// </summary>
internal static class ProviderTierResolutions
{
    const string UnverifiedCatalogNote = "Which credential listed this model is not recorded; it may not be usable with the configured credential.";

    /// <summary>
    /// Explains one tier from the supplied provider snapshot, without changing it.
    /// </summary>
    /// <param name="providerId">The requested provider, including when it is missing.</param>
    /// <param name="provider">The current or proposed configuration, or null when missing.</param>
    /// <param name="tier">The requested tier.</param>
    /// <returns>The model resolution and recorded discovery status.</returns>
    internal static ProviderTierResolution Resolve(AIProviderId providerId, ConfiguredAIProvider? provider, ModelTier tier)
    {
        var resolution = provider is null
            ? new TierModelResolved(tier, ModelName.NotSet, TierModelSource.Unsatisfied, $"AI provider {providerId} could not be found.")
            : TierModelResolution.Explain(provider, tier);

        var reason = provider is not null
            && resolution.Source is TierModelSource.Configured or TierModelSource.Derived or TierModelSource.Borrowed
            && provider.AvailableModels.Contains(resolution.Model)
            && ProviderCatalogs.UsabilityOf(provider) == ModelUsability.Unknown
                ? $"{resolution.Reason} {UnverifiedCatalogNote}"
                : resolution.Reason;

        return new(
            tier,
            resolution.Model,
            resolution.Source,
            reason,
            provider?.ModelDiscoveryFailure ?? string.Empty,
            provider?.ModelsDiscoveredAt ?? default);
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;

namespace Cratis.AI.Decisions.Configuring;

/// <summary>
/// Records the approved origin for the credential in the accompanying Jev selection.
/// </summary>
/// <param name="Origin">The canonical effective origin.</param>
[EventType]
public record JevCredentialBound(string Origin);

/// <summary>
/// Validates the current Jev credential against its recorded destination.
/// </summary>
internal static class JevCredentialBinding
{
    /// <summary>Checks the current Jev endpoint against the approved origin.</summary>
    /// <param name="binding">The recorded origin for this revision.</param>
    /// <param name="endpoint">The current effective endpoint.</param>
    /// <returns>Whether the current endpoint matches the binding.</returns>
    internal static bool Matches(string binding, DecisionEngineEndpoint endpoint) =>
        !string.IsNullOrEmpty(binding) && string.Equals(binding, CredentialBinding.CanonicalOrigin(endpoint.Value), StringComparison.Ordinal);
}

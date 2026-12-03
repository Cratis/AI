// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Egress;

/// <summary>
/// Provider origin preflight for host-owned launchers. This does not check DNS, pin sockets, authorize credentials, or expose built-in engine pins.
/// Registered only when the host opts into guarded AI egress.
/// </summary>
public sealed class OutboundOriginPolicy
{
    readonly OutboundOptions _providers;

    /// <summary>Initializes preflight with the host's provider origins.</summary>
    /// <param name="providers">The immutable provider origin approvals.</param>
    internal OutboundOriginPolicy(OutboundOptions providers) => _providers = providers;

    /// <summary>Checks whether the URI's exact provider origin is host-approved.</summary>
    /// <param name="uri">The URI the host plans to send to.</param>
    /// <returns>Whether the provider origin has an entry; not whether its resolved address is approved.</returns>
    public bool IsAllowed(Uri uri) => _providers.IsAllowed(uri);
}

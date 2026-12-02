// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Egress;

/// <summary>
/// A read-only view of the host's configured AI egress origins, registered by <c>AddCratisAI</c>.
/// </summary>
/// <remarks>
/// Origin approval does not bind a credential to an endpoint or validate its DNS answers.
/// A child process still needs its own network policy to restrict its sockets.
/// </remarks>
public sealed class OutboundOriginPolicy
{
    readonly Func<Uri, bool> _isAllowed;

    /// <summary>Initializes a new instance of the <see cref="OutboundOriginPolicy"/> class.</summary>
    /// <param name="isAllowed">The origin check shared with the guarded transport.</param>
    internal OutboundOriginPolicy(Func<Uri, bool> isAllowed) => _isAllowed = isAllowed;

    /// <summary>Checks whether the URI names an allowed HTTP or HTTPS origin, without connecting.</summary>
    /// <param name="uri">The effective URI the host intends to hand off.</param>
    /// <returns>Whether its canonical scheme, host, and port are allowed. Invalid URIs are denied.</returns>
    public bool IsAllowed(Uri? uri) => uri is not null && _isAllowed(uri);
}

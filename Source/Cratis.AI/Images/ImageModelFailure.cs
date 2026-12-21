// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Images;

/// <summary>A classified failure of an image request.</summary>
/// <param name="Kind">The failure callers can branch on.</param>
/// <param name="Reason">Why the request was not served.</param>
/// <param name="RetryAfter">How long to wait before another attempt, if known.</param>
public record ImageModelFailure(ImageModelFailureKind Kind, string Reason, TimeSpan? RetryAfter = null)
{
    /// <summary>Gets whether retrying could succeed.</summary>
    public bool IsTransient => Kind is ImageModelFailureKind.RateLimited or ImageModelFailureKind.Unavailable;

    /// <summary>Gets whether dispatch only found providers already paused after a rate limit.</summary>
    internal bool IsCoolingDown { get; init; }

    /// <summary>Creates a failure for a purpose without a suitable image provider.</summary>
    /// <param name="reason">Why no provider could serve the request.</param>
    /// <returns>The failure.</returns>
    public static ImageModelFailure NoImageProvider(string reason) => new(ImageModelFailureKind.NoImageProvider, reason);

    /// <summary>Creates a content policy refusal.</summary>
    /// <param name="reason">Why the request was refused.</param>
    /// <returns>The failure.</returns>
    public static ImageModelFailure Refused(string reason) => new(ImageModelFailureKind.Refused, reason);

    /// <summary>Creates a rate-limit failure.</summary>
    /// <param name="reason">Why the request was throttled.</param>
    /// <param name="retryAfter">How long to wait before another attempt, if known.</param>
    /// <returns>The failure.</returns>
    public static ImageModelFailure RateLimited(string reason, TimeSpan? retryAfter = null) => new(ImageModelFailureKind.RateLimited, reason, retryAfter);

    /// <summary>Creates a failure for exhausted quota.</summary>
    /// <param name="reason">Why quota is unavailable.</param>
    /// <returns>The failure.</returns>
    public static ImageModelFailure QuotaExhausted(string reason) => new(ImageModelFailureKind.QuotaExhausted, reason);

    /// <summary>Creates a request validation failure.</summary>
    /// <param name="reason">What needs to change in the request.</param>
    /// <returns>The failure.</returns>
    public static ImageModelFailure InvalidRequest(string reason) => new(ImageModelFailureKind.InvalidRequest, reason);

    /// <summary>Creates a temporary availability failure.</summary>
    /// <param name="reason">Why the service was unavailable.</param>
    /// <param name="retryAfter">How long to wait before another attempt, if known.</param>
    /// <returns>The failure.</returns>
    public static ImageModelFailure Unavailable(string reason, TimeSpan? retryAfter = null) => new(ImageModelFailureKind.Unavailable, reason, retryAfter);

    /// <summary>Creates a failure for an otherwise unsuccessful response.</summary>
    /// <param name="reason">Why the request failed.</param>
    /// <returns>The failure.</returns>
    public static ImageModelFailure Failed(string reason) => new(ImageModelFailureKind.Failed, reason);

    /// <summary>Creates a failure for a request that did not finish in time; it is not transient, so it is never retried.</summary>
    /// <param name="reason">What did not finish in time.</param>
    /// <returns>The failure.</returns>
    public static ImageModelFailure TimedOut(string reason) => new(ImageModelFailureKind.TimedOut, reason);
}

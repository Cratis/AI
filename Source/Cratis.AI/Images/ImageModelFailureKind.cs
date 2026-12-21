// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Images;

/// <summary>Why an image request could not be served.</summary>
public enum ImageModelFailureKind
{
    /// <summary>No provider configured for the purpose can perform the requested operation.</summary>
    NoImageProvider = 0,

    /// <summary>The provider refused the request under its content policy.</summary>
    Refused = 1,

    /// <summary>The provider temporarily throttled the request.</summary>
    RateLimited = 2,

    /// <summary>The provider has run out of quota.</summary>
    QuotaExhausted = 3,

    /// <summary>The supplied prompt, image or options are invalid.</summary>
    InvalidRequest = 4,

    /// <summary>The image service is temporarily unavailable.</summary>
    Unavailable = 5,

    /// <summary>The provider could not complete the request or returned an unusable response.</summary>
    Failed = 6,

    /// <summary>
    /// The request did not finish in time. It is not retried: the provider may still complete and bill a request it received.
    /// </summary>
    TimedOut = 7,
}

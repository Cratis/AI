// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_generating;

public class and_the_vendor_rate_limits : given.an_image_endpoint
{
    ImageModelFailure _failure;

    async Task Because()
    {
        var result = await Generate(HttpStatusCode.TooManyRequests, "{}", TimeSpan.FromSeconds(3));
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_return_a_rate_limit_failure() => _failure.Kind.ShouldEqual(ImageModelFailureKind.RateLimited);
    [Fact] void should_preserve_the_retry_interval() => _failure.RetryAfter.ShouldEqual(TimeSpan.FromSeconds(3));
}

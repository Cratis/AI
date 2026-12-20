// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.AI.Images.for_ManagedImageModel.when_generating;

public class and_the_throttled_provider_is_cooling_down_on_retry : given.an_inner_model
{
    readonly TimeSpan _retryAfter = TimeSpan.FromSeconds(5);
    ImageModelFailure _failure;

    void Establish() => _inner.Generate(Arg.Any<string>(), Arg.Any<ImageSize>(), Arg.Any<int>(), _purpose, Arg.Any<CancellationToken>())
        .Returns(
            (Result<GeneratedImages, ImageModelFailure>)ImageModelFailure.RateLimited("Throttled", _retryAfter),
            ImageModelFailure.RateLimited("Cooling down", TimeSpan.FromMinutes(2)) with { IsCoolingDown = true });

    async Task Because()
    {
        var result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_report_the_rate_limit() => _failure.Kind.ShouldEqual(ImageModelFailureKind.RateLimited);
    [Fact] void should_preserve_the_vendor_retry_interval() => _failure.RetryAfter.ShouldEqual(_retryAfter);
    [Fact] void should_not_wait_again_for_a_paused_provider() => Assert.Equal([_retryAfter], _waits);
}

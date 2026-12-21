// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.AI.Images.for_ManagedImageModel.when_generating;

/// <summary>
/// A timed-out request may still be completed and billed by the vendor, so it is never sent again.
/// </summary>
public class and_the_request_times_out : given.an_inner_model
{
    ImageModelFailure _failure;

    void Establish() => _inner.Generate(Arg.Any<string>(), Arg.Any<ImageSize>(), Arg.Any<int>(), _purpose, Arg.Any<CancellationToken>())
        .Returns((Result<GeneratedImages, ImageModelFailure>)ImageModelFailure.TimedOut("The image API did not respond in time"));

    async Task Because()
    {
        var result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_return_the_timeout() => _failure.Kind.ShouldEqual(ImageModelFailureKind.TimedOut);

    [Fact]
    async Task should_not_retry() =>
        await _inner.Received(1).Generate(Arg.Any<string>(), Arg.Any<ImageSize>(), Arg.Any<int>(), _purpose, Arg.Any<CancellationToken>());
}

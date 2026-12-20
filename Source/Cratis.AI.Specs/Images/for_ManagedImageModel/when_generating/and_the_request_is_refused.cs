// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Usage.Recording;
using Cratis.Monads;

namespace Cratis.AI.Images.for_ManagedImageModel.when_generating;

public class and_the_request_is_refused : given.an_inner_model
{
    ImageModelFailure _failure;

    void Establish() => _inner.Generate(Arg.Any<string>(), Arg.Any<ImageSize>(), Arg.Any<int>(), _purpose, Arg.Any<CancellationToken>())
        .Returns((Result<GeneratedImages, ImageModelFailure>)ImageModelFailure.Refused("Policy refusal"));

    async Task Because()
    {
        var result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_return_the_refusal() => _failure.Kind.ShouldEqual(ImageModelFailureKind.Refused);

    [Fact]
    async Task should_not_retry() =>
        await _inner.Received(1).Generate(Arg.Any<string>(), Arg.Any<ImageSize>(), Arg.Any<int>(), _purpose, Arg.Any<CancellationToken>());

    [Fact]
    async Task should_not_record_usage() =>
        await _commands.DidNotReceive().Execute(Arg.Any<RecordAgentSessionUsageWithCapacity>());
}

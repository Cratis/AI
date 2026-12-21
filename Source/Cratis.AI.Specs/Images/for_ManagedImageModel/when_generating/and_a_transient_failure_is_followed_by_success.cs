// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Usage.Recording;
using Cratis.Monads;

namespace Cratis.AI.Images.for_ManagedImageModel.when_generating;

public class and_a_transient_failure_is_followed_by_success : given.an_inner_model
{
    Result<GeneratedImages, ImageModelFailure> _result;

    void Establish() => _inner.Generate(Arg.Any<string>(), Arg.Any<ImageSize>(), Arg.Any<int>(), _purpose, Arg.Any<CancellationToken>())
        .Returns(ImageModelFailure.Unavailable("Busy", TimeSpan.FromSeconds(1)), Images());

    async Task Because() => _result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);

    [Fact] void should_return_the_successful_retry() => _result.IsSuccess.ShouldBeTrue();
    [Fact] void should_wait_for_the_vendor_retry_interval() => Assert.Equal([TimeSpan.FromSeconds(1)], _waits);

    [Fact]
    async Task should_make_two_calls() =>
        await _inner.Received(2).Generate(Arg.Any<string>(), Arg.Any<ImageSize>(), Arg.Any<int>(), _purpose, Arg.Any<CancellationToken>());

    [Fact]
    async Task should_attribute_the_success_once_even_without_vendor_usage() =>
        await _commands.Received(1).Execute(Arg.Is<RecordAgentSessionUsageWithCapacity>(command =>
            command.Purpose == _purpose && command.Provider == _provider && command.InputTokens == null && command.OutputTokens == null));
}

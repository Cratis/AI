// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Usage;
using Cratis.AI.Usage.Recording;
using Cratis.Monads;

namespace Cratis.AI.Images.for_ManagedImageModel.when_generating;

public class and_the_inner_model_succeeds_with_usage : given.an_inner_model
{
    void Establish() => _inner.Generate(Arg.Any<string>(), Arg.Any<ImageSize>(), Arg.Any<int>(), _purpose, Arg.Any<CancellationToken>())
        .Returns((Result<GeneratedImages, ImageModelFailure>)Images(new(100, 20)));

    async Task Because() => await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);

    [Fact]
    async Task should_record_usage_for_the_actual_model_and_provider_under_the_purpose() =>
        await _commands.Received(1).Execute(Arg.Is<RecordAgentSessionUsageWithCapacity>(command =>
            command.Purpose == _purpose && command.Model == (ModelName)"gpt-image-1" && command.Provider == _provider &&
            command.InputTokens == new InputTokens(100) && command.OutputTokens == new OutputTokens(20)));
}

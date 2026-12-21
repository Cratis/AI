// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.when_generating;

public class and_the_prompt_is_empty : given.an_openai_provider_with_an_image_model
{
    ImageModelFailure _failure;

    async Task Because()
    {
        var result = await _model.Generate(" ", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_report_an_invalid_request() => _failure.Kind.ShouldEqual(ImageModelFailureKind.InvalidRequest);

    [Fact]
    async Task should_not_call_the_provider() =>
        await _openAI.DidNotReceive().Generate(Arg.Any<ImageGenerationRequest>(), Arg.Any<CancellationToken>());
}

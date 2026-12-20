// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.when_editing;

public class and_the_input_is_mislabelled : given.an_openai_provider_with_an_image_model
{
    ImageModelFailure _failure;

    async Task Because()
    {
        var result = await _model.Edit(new(new byte[] { 0xff, 0xd8, 0xff }, "image/png"), "Add a tree", ImageSize.Square, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_reject_the_input() => _failure.Kind.ShouldEqual(ImageModelFailureKind.InvalidRequest);

    [Fact]
    async Task should_not_send_the_image_to_the_provider() =>
        await _openAI.DidNotReceive().Edit(Arg.Any<ImageEditRequest>(), Arg.Any<CancellationToken>());
}

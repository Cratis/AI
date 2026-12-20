// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.when_editing;

public class and_the_only_image_model_cannot_edit : given.all_dependencies
{
    ImageModelFailure _failure;

    void Establish()
    {
        var provider = AIProviderId.New();
        AgentUses(provider);
        ProviderOffers(provider, AIProviderType.OpenAI, "dall-e-3");
    }

    async Task Because()
    {
        var result = await _model.Edit(new(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }, "image/png"), "Add a tree", ImageSize.Square, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_report_that_no_image_provider_can_edit() => _failure.Kind.ShouldEqual(ImageModelFailureKind.NoImageProvider);

    [Fact]
    async Task should_not_send_the_image_to_the_provider() =>
        await _openAI.DidNotReceive().Edit(Arg.Any<ImageEditRequest>(), Arg.Any<CancellationToken>());
}

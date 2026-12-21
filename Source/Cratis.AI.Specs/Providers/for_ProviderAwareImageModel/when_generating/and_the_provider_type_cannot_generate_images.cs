// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.when_generating;

public class and_the_provider_type_cannot_generate_images : given.all_dependencies
{
    ImageModelFailure _failure;

    void Establish()
    {
        var provider = AIProviderId.New();
        AgentUses(provider);
        ProviderOffers(provider, AIProviderType.Anthropic, "gpt-image-1");
    }

    async Task Because()
    {
        var result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_report_that_no_image_provider_is_available() => _failure.Kind.ShouldEqual(ImageModelFailureKind.NoImageProvider);
}

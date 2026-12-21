// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;
using Cratis.AI.Providers.Pools;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.when_generating;

public class and_a_pool_member_cannot_generate_images_and_the_next_can : given.all_dependencies
{
    readonly AIProviderId _second = AIProviderId.New();
    GeneratedImages _images;

    void Establish()
    {
        var first = AIProviderId.New();
        var pool = AIProviderPoolId.New();
        AgentUses(pool: pool);
        PoolHas(pool, first, _second);
        ProviderOffers(first, AIProviderType.Anthropic, "claude-opus");
        ProviderOffers(_second, AIProviderType.OpenAI, "gpt-image-1");
    }

    async Task Because()
    {
        var result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetResult(out _images));
    }

    [Fact] void should_serve_the_request_from_the_image_provider() => _images.Provider.ShouldEqual(_second);

    [Fact]
    async Task should_not_send_the_request_to_the_incapable_provider() =>
        await _anthropic.DidNotReceive().Generate(Arg.Any<ImageGenerationRequest>(), Arg.Any<CancellationToken>());
}

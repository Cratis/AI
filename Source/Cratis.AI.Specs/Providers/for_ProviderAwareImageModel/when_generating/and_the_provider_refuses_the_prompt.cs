// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;
using Cratis.AI.Providers.Pools;
using Cratis.Monads;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.when_generating;

public class and_the_provider_refuses_the_prompt : given.all_dependencies
{
    ImageModelFailure _failure;

    void Establish()
    {
        var first = AIProviderId.New();
        var second = AIProviderId.New();
        var pool = AIProviderPoolId.New();
        AgentUses(pool: pool);
        PoolHas(pool, first, second);
        ProviderOffers(first, AIProviderType.OpenAI, "gpt-image-1");
        ProviderOffers(second, AIProviderType.OpenAI, "dall-e-3");
        _openAI.Generate(Arg.Is<ImageGenerationRequest>(request => request.Provider.Id == first), Arg.Any<CancellationToken>())
            .Returns((Result<GeneratedImages, ImageModelFailure>)ImageModelFailure.Refused("Policy refusal"));
    }

    async Task Because()
    {
        var result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_return_the_refusal() => _failure.Kind.ShouldEqual(ImageModelFailureKind.Refused);

    [Fact]
    async Task should_not_try_another_provider() =>
        await _openAI.Received(1).Generate(Arg.Any<ImageGenerationRequest>(), Arg.Any<CancellationToken>());
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;
using Cratis.AI.Providers.Pools;
using Cratis.Monads;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.when_generating;

public class and_the_only_pool_member_rate_limits : given.all_dependencies
{
    readonly TimeSpan _retryAfter = TimeSpan.FromSeconds(7);
    ImageModelFailure _failure;

    void Establish()
    {
        var pool = AIProviderPoolId.New();
        var provider = AIProviderId.New();
        AgentUses(pool: pool);
        PoolHas(pool, provider);
        ProviderOffers(provider, AIProviderType.OpenAI, "gpt-image-1");
        _openAI.Generate(Arg.Any<ImageGenerationRequest>(), Arg.Any<CancellationToken>())
            .Returns((Result<GeneratedImages, ImageModelFailure>)ImageModelFailure.RateLimited("Throttled", _retryAfter));
    }

    async Task Because()
    {
        var result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_report_the_rate_limit() => _failure.Kind.ShouldEqual(ImageModelFailureKind.RateLimited);
    [Fact] void should_preserve_the_vendor_retry_interval() => _failure.RetryAfter.ShouldEqual(_retryAfter);
}

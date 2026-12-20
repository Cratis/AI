// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;
using Cratis.AI.Providers.RateLimiting;
using Cratis.Monads;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.when_generating;

public class and_the_provider_rate_limits : given.an_openai_provider_with_an_image_model
{
    ImageModelFailure _failure;

    void Establish() => _openAI.Generate(Arg.Any<ImageGenerationRequest>(), Arg.Any<CancellationToken>())
        .Returns((Result<GeneratedImages, ImageModelFailure>)ImageModelFailure.RateLimited("Throttled"));

    async Task Because()
    {
        var result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_report_the_rate_limit() => _failure.Kind.ShouldEqual(ImageModelFailureKind.RateLimited);

    [Fact]
    async Task should_record_the_limit_for_that_provider() =>
        await _commandPipeline.Received(1).Execute(Arg.Is<RecordProviderRateLimited>(command => command.Provider == _provider));
}

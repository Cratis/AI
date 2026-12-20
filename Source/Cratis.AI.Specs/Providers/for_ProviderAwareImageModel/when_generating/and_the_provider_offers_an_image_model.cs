// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_ProviderAwareImageModel.when_generating;

public class and_the_provider_offers_an_image_model : given.an_openai_provider_with_an_image_model
{
    GeneratedImages _images;

    async Task Because()
    {
        var result = await _model.Generate("A landscape", ImageSize.Square, 1, _purpose);
        Assert.True(result.TryGetResult(out _images));
    }

    [Fact] void should_choose_the_preferred_image_model() => _images.Model.ShouldEqual((ModelName)"gpt-image-1");
    [Fact] void should_name_the_actual_provider() => _images.Provider.ShouldEqual(_provider);
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.for_AIModelCapabilities.when_describing_a_model;

public class and_the_model_generates_images
{
    [Theory]
    [InlineData("gpt-image-1")]
    [InlineData("dall-e-3")]
    public void should_only_support_image_generation(string model) =>
        Assert.Equal([AIModelCapability.ImageGeneration], AIModelCapabilities.For((ModelName)model));
}

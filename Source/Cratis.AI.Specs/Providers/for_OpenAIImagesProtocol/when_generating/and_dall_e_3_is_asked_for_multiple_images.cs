// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_generating;

public class and_dall_e_3_is_asked_for_multiple_images : given.an_image_endpoint
{
    [Theory]
    [InlineData("dall-e-3")]
    [InlineData("deployment-DALL-E-3")]
    public async Task should_reject_the_request_without_calling_the_vendor(string model)
    {
        var provider = new ConfiguredAIProvider(_providerId, AIProviderType.OpenAI, AIProviderApiKey.NotSet);
        var result = await Generate(HttpStatusCode.OK, ImageResponse, generation: new("A landscape", ImageSize.Square, 2, provider, model));

        Assert.True(result.TryGetError(out var failure));
        failure.Kind.ShouldEqual(ImageModelFailureKind.InvalidRequest);
        _requests.ShouldEqual(0);
    }
}

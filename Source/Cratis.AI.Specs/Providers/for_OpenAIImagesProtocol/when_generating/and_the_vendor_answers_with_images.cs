// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Images;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_generating;

public class and_the_vendor_answers_with_images : given.an_image_endpoint
{
    GeneratedImages _images;

    async Task Because()
    {
        var result = await Generate(HttpStatusCode.OK, ImageResponse);
        Assert.True(result.TryGetResult(out _images));
    }

    [Fact] void should_return_the_decoded_bytes() => Assert.Equal(_png, _images.Images.Single().Data.ToArray());
    [Fact] void should_return_the_detected_media_type() => _images.Images.Single().MediaType.ShouldEqual("image/png");
    [Fact] void should_return_vendor_usage() => _images.Usage.ShouldEqual(new Cratis.AI.LanguageModels.LanguageModelUsage(12, 34));
    [Fact] void should_report_response_headers_to_the_quota_tracker() => _quotaTracker.Received(1).Report(_providerId, AIProviderType.OpenAI, Arg.Any<HttpResponseMessage>());
}

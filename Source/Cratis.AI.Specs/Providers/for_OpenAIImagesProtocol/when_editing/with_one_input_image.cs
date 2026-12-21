// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Images;
using Cratis.AI.Providers.AzureOpenAI;
using Cratis.AI.Providers.OpenAI;
using Cratis.AI.Providers.OpenAICompatible;
using Logging = Microsoft.Extensions.Logging.Abstractions;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_editing;

public class with_one_input_image : given.an_image_endpoint
{
    [Theory]
    [InlineData(AIProviderType.OpenAI, "https://api.openai.com/v1/images/edits", "image", "Authorization")]
    [InlineData(AIProviderType.AzureOpenAI, "https://vendor.example/openai/deployments/gpt-image-1/images/edits?api-version=2025-04-01-preview", "image[]", "api-key")]
    [InlineData(AIProviderType.OpenAICompatible, "https://vendor.example/v1/images/edits", "image", "Authorization")]
    public async Task should_send_the_vendor_multipart_contract(AIProviderType vendor, string endpoint, string imageField, string authHeader)
    {
        using var http = new HttpClient(new ImageEndpoint(async request =>
        {
            _requests++;
            request.Method.ShouldEqual(HttpMethod.Post);
            request.RequestUri!.AbsoluteUri.ShouldEqual(endpoint);
            request.Headers.Contains(authHeader).ShouldBeTrue();
            var parts = Assert.IsType<MultipartFormDataContent>(request.Content)
                .ToDictionary(part => part.Headers.ContentDisposition!.Name!.Trim('"'), StringComparer.Ordinal);
            var image = parts[imageField];
            image.Headers.ContentDisposition!.FileName!.Trim('"').ShouldEqual("image.png");
            image.Headers.ContentType!.MediaType.ShouldEqual("image/png");
            Assert.Equal(_png, await image.ReadAsByteArrayAsync());
            (await parts["prompt"].ReadAsStringAsync()).ShouldEqual("Add a tree");
            (await parts["model"].ReadAsStringAsync()).ShouldEqual("gpt-image-1");
            (await parts["size"].ReadAsStringAsync()).ShouldEqual("1024x1024");
            (await parts["n"].ReadAsStringAsync()).ShouldEqual("1");
            parts.ContainsKey("response_format").ShouldBeFalse();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ImageResponse) };
        }));
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(http);
        var provider = new ConfiguredAIProvider(_providerId, vendor, "test-key") { Endpoint = "https://vendor.example" };

        var result = await Client(vendor, factory).Edit(new(new(_png, "image/png"), "Add a tree", ImageSize.Square, provider, "gpt-image-1"), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        _requests.ShouldEqual(1);
    }

    IAIProviderImageGenerationClient Client(AIProviderType vendor, IHttpClientFactory factory) => vendor switch
    {
        AIProviderType.OpenAI => new OpenAIProviderClient(factory, _quotaTracker, Logging.NullLogger<OpenAIProviderClient>.Instance),
        AIProviderType.AzureOpenAI => new AzureOpenAIProviderClient(factory, _quotaTracker, Logging.NullLogger<AzureOpenAIProviderClient>.Instance),
        _ => new OpenAICompatibleProviderClient(factory, _quotaTracker, Logging.NullLogger<OpenAICompatibleProviderClient>.Instance),
    };
}

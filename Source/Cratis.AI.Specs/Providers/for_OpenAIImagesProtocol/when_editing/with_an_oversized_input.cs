// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Images;
using Logging = Microsoft.Extensions.Logging.Abstractions;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_editing;

public class with_an_oversized_input : given.an_image_endpoint
{
    ImageModelFailure _failure;

    async Task Because()
    {
        using var http = new HttpClient(new ImageEndpoint(_ =>
        {
            _requests++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(ImageResponse) });
        }));
        var provider = new ConfiguredAIProvider(_providerId, AIProviderType.OpenAI, AIProviderApiKey.NotSet);
        var call = new ChatCompletionsCall(http, new Uri("https://vendor.example/v1/images/edits"), "gpt-image-1", _ => { }, provider.Type, _providerId, provider.ApiKey, _quotaTracker, Logging.NullLogger.Instance);
        var bytes = new byte[OpenAIImagesProtocol.MaxEditImageBytes + 1];
        _png.CopyTo(bytes, 0);
        var result = await OpenAIImagesProtocol.Edit(call, new(new(bytes, "image/png"), "Add a tree", ImageSize.Square, provider, "gpt-image-1"));
        Assert.True(result.TryGetError(out _failure));
    }

    [Fact] void should_reject_the_input() => _failure.Kind.ShouldEqual(ImageModelFailureKind.InvalidRequest);
    [Fact] void should_not_send_a_request() => _requests.ShouldEqual(0);
}

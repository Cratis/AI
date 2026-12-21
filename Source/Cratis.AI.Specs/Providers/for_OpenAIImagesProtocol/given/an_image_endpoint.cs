// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;
using Cratis.AI.Images;
using Cratis.AI.Providers.Pools;
using Cratis.Monads;
using Logging = Microsoft.Extensions.Logging.Abstractions;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.given;

public class an_image_endpoint : Specification
{
    protected const string ImageResponse = """{"data":[{"b64_json":"iVBORw0KGgo="}],"usage":{"input_tokens":12,"output_tokens":34}}""";
    protected static readonly byte[] _png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
    protected readonly AIProviderId _providerId = AIProviderId.New();
    protected int _requests;
    protected IAIProviderQuotaTracker _quotaTracker;

    void Establish() => _quotaTracker = Substitute.For<IAIProviderQuotaTracker>();

    protected Task<Result<GeneratedImages, ImageModelFailure>> Generate(HttpStatusCode status, string responseBody, TimeSpan? retryAfter = null, ImageGenerationRequest? generation = null) =>
        Generate(status, new StringContent(responseBody), retryAfter, generation);

    protected async Task<Result<GeneratedImages, ImageModelFailure>> Generate(HttpStatusCode status, HttpContent content, TimeSpan? retryAfter = null, ImageGenerationRequest? generation = null)
    {
        using var http = new HttpClient(new ImageEndpoint(_ =>
        {
            _requests++;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = content,
                Headers = { RetryAfter = retryAfter is { } wait ? new RetryConditionHeaderValue(wait) : null },
            });
        }));
        var provider = new ConfiguredAIProvider(_providerId, AIProviderType.OpenAI, AIProviderApiKey.NotSet);
        generation ??= new("A landscape", ImageSize.Square, 1, provider, "gpt-image-1");
        var call = new ChatCompletionsCall(http, new Uri("https://vendor.example/v1/images/generations"), generation.Model, _ => { }, provider.Type, _providerId, provider.ApiKey, _quotaTracker, Logging.NullLogger.Instance);
        return await OpenAIImagesProtocol.Generate(call, generation);
    }

    protected sealed class ImageEndpoint(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }
}

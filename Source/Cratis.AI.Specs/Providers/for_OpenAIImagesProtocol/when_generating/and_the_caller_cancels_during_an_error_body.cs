// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Images;
using Logging = Microsoft.Extensions.Logging.Abstractions;

namespace Cratis.AI.Providers.for_OpenAIImagesProtocol.when_generating;

public class and_the_caller_cancels_during_an_error_body : given.an_image_endpoint
{
    [Fact]
    public async Task should_propagate_the_cancellation()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await using var body = new StalledBody(caller);
        using var http = new HttpClient(new ImageEndpoint(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StreamContent(body),
        })));
        var provider = new ConfiguredAIProvider(_providerId, AIProviderType.OpenAI, AIProviderApiKey.NotSet);
        var call = new ChatCompletionsCall(http, new Uri("https://vendor.example/v1/images/generations"), "gpt-image-1", _ => { }, provider.Type, _providerId, provider.ApiKey, _quotaTracker, Logging.NullLogger.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OpenAIImagesProtocol.Generate(
            call, new("A landscape", ImageSize.Square, 1, provider, "gpt-image-1"), caller.Token));
    }

    sealed class StalledBody(CancellationTokenSource caller) : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await caller.CancelAsync();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }
}

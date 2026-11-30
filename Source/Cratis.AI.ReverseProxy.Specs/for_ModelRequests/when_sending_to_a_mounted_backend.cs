// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Protocols;

namespace Cratis.AI.ReverseProxy.Transport.for_ModelRequests;

public class when_sending_to_a_mounted_backend : Specification
{
    const string ExampleKey = "example";
    readonly ModelEndpoint _endpoint = new("test", "Test", "http://backend.invalid/mount/v1/", AIProtocol.OpenAI | AIProtocol.Anthropic, [], ExampleKey);
    readonly Observer _observer = new();
    ObservedRequest _messages;
    ObservedRequest _list;
    ObservedRequest _completion;
    ObservedRequest _created;

    async Task Because()
    {
        using var client = new HttpClient(_observer);
        using var transport = new DirectModelTransport(client);
        _messages = await Send(transport, HttpMethod.Post, "/v1/messages", version: false);
        _list = await Send(transport, HttpMethod.Get, "/v1/models?limit=10", version: true);
        _completion = await Send(transport, HttpMethod.Post, "/v1/chat/completions", version: false);
        using var created = ModelRequests.Create(_endpoint, HttpMethod.Post, "/v1/messages", [], null);
        _created = ObservedRequest.From(created);
    }

    [Fact] void should_use_only_the_api_key_for_messages() => _messages.ShouldEqual(new ObservedRequest("/mount/v1/messages", ExampleKey, null));
    [Fact] void should_use_only_the_api_key_for_an_anthropic_listing() => _list.ShouldEqual(new ObservedRequest("/mount/v1/models?limit=10", ExampleKey, null));
    [Fact] void should_use_only_bearer_for_openai() => _completion.ShouldEqual(new ObservedRequest("/mount/v1/chat/completions", null, $"Bearer {ExampleKey}"));
    [Fact] void should_use_the_original_path_when_creating_a_request() => _created.ShouldEqual(_messages);

    async Task<ObservedRequest> Send(DirectModelTransport transport, HttpMethod method, string path, bool version)
    {
        using var request = new HttpRequestMessage(method, $"http://test.models.proxy{path}");
        if (version)
        {
            request.Headers.TryAddWithoutValidation(AIProtocols.AnthropicVersionHeader, AIProtocols.DefaultAnthropicVersion);
        }

        using var response = await transport.Send(_endpoint, request, CancellationToken.None);
        return _observer.Request;
    }

    sealed record ObservedRequest(string Path, string? Key, string? Authorization)
    {
        public static ObservedRequest From(HttpRequestMessage request) => new(
            request.RequestUri.PathAndQuery,
            request.Headers.TryGetValues("x-api-key", out var keys) ? keys.Single() : null,
            request.Headers.Authorization?.ToString());
    }

    sealed class Observer : HttpMessageHandler
    {
        public ObservedRequest Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = ObservedRequest.From(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}

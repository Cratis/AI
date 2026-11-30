// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.Protocols;

namespace Cratis.AI.ReverseProxy.Discovery.for_ModelDiscovery;

public class when_probing_a_model_listing : Specification
{
    const string ExampleKey = "example";
    ProbeBackend _openAIBackend;
    ProbeBackend _anthropicBackend;
    DiscoveryResult _openAI;
    DiscoveryResult _anthropic;

    async Task Because()
    {
        using var openAIBackend = new ProbeBackend(AIProtocol.OpenAI);
        using var anthropicBackend = new ProbeBackend(AIProtocol.Anthropic);
        _openAIBackend = openAIBackend;
        _anthropicBackend = anthropicBackend;
        _openAI = await Discover(openAIBackend);
        _anthropic = await Discover(anthropicBackend);
    }

    [Fact] void should_discover_an_openai_backend_on_the_first_request() => _openAIBackend.Requests.Count.ShouldEqual(1);
    [Fact] void should_list_the_openai_models() => _openAI.Models.Select(model => model.Name).ShouldContainOnly(["openai-model"]);
    [Fact] void should_try_anthropic_on_the_same_listing_uri() =>
        Assert.Equal(["/mount/v1/models", "/mount/v1/models"], _anthropicBackend.Requests.Select(request => request.Uri.AbsolutePath));
    [Fact] void should_use_the_anthropic_version_and_key_without_bearer() =>
        _anthropicBackend.Requests[1].ShouldEqual(new ProbeRequest(_anthropicBackend.Requests[0].Uri, null, ExampleKey, AIProtocols.DefaultAnthropicVersion));
    [Fact] void should_list_the_anthropic_models() => _anthropic.Models.Select(model => model.Name).ShouldContainOnly(["anthropic-model"]);

    static async Task<DiscoveryResult> Discover(HttpMessageHandler backend)
    {
        using var client = new HttpClient(backend, disposeHandler: false);
        return await new ModelDiscovery(client).Probe("http://backend.invalid/mount/v1/", ExampleKey, CancellationToken.None);
    }

    sealed record ProbeRequest(Uri Uri, string? Authorization, string? ApiKey, string? Version);

    sealed class ProbeBackend(AIProtocol protocol) : HttpMessageHandler
    {
        public List<ProbeRequest> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var observed = new ProbeRequest(request.RequestUri, request.Headers.Authorization?.ToString(), Header("x-api-key"), Header(AIProtocols.AnthropicVersionHeader));
            Requests.Add(observed);
            var listing = protocol switch
            {
                AIProtocol.OpenAI when observed.Authorization == $"Bearer {ExampleKey}" => """{"object":"list","data":[{"id":"openai-model"}]}""",
                AIProtocol.Anthropic when observed.Authorization is null && observed.ApiKey == ExampleKey && observed.Version == AIProtocols.DefaultAnthropicVersion =>
                    """{"has_more":false,"data":[{"id":"anthropic-model"}]}""",
                _ => null
            };
            return Task.FromResult(listing is null
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(listing) });

            string? Header(string name) => request.Headers.TryGetValues(name, out var values) ? values.Single() : null;
        }
    }
}

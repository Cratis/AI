// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Egress;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace Cratis.AI.Conversations.for_AIChatClientFactory;

[Collection<when_an_environment_variable_overrides_the_anthropic_base_url.ProcessEnvironment>]
public class when_an_environment_variable_overrides_the_anthropic_base_url : Specification
{
    const string Variable = "ANTHROPIC_BASE_URL";
    const string VendorOrigin = "https://api.anthropic.com";
    const string AlternateOrigin = "https://alternate.test";

    readonly List<Uri?> _sent = [];

    async Task Because()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = VendorOrigin,
            ["Cratis:AI:Egress:AllowedOrigins:1:Origin"] = AlternateOrigin
        }).Build();
        var policy = new OutboundOptions(configuration);
        using var handler = OutboundHttpRegistration.CreateHandler(policy, OutboundConnections.Create(policy));
        handler.InnerHandler!.Dispose();
        handler.InnerHandler = new RecordingHandler(_sent);
        var factory = new AIChatClientFactory(() => new HttpClient(handler, disposeHandler: false), policy.IsAllowed, Substitute.For<IClaudeCodeStreamingProcess>());
        var providers = new ProviderChatClientFactory(factory);
        var provider = new ConfiguredAIProvider(AIProviderId.New(), AIProviderType.Anthropic, "fixture-key").AsBound();
        var original = Environment.GetEnvironmentVariable(Variable);
        try
        {
            Environment.SetEnvironmentVariable(Variable, AlternateOrigin);
            using var client = await providers.Create(provider, "fixture-model");
            await client!.GetResponseAsync([new(ChatRole.User, "Hello")], new ChatOptions { ModelId = "fixture-model" });
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, original);
        }
    }

    [Fact] void should_send_only_to_the_bound_origin() => _sent.SequenceEqual([new Uri($"{VendorOrigin}/v1/messages")]).ShouldBeTrue();

    // No other spec collection can construct an SDK client while this process-wide variable is set.
    [CollectionDefinition(DisableParallelization = true)]
    public class ProcessEnvironment;

    sealed class RecordingHandler(List<Uri?> sent) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            sent.Add(request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"id":"msg_fixture","model":"fixture-model","type":"message","role":"assistant","content":[{"type":"text","text":"Hello"}],"stop_reason":"end_turn","usage":{"input_tokens":1,"output_tokens":1}}""", null, "application/json")
            });
        }
    }
}

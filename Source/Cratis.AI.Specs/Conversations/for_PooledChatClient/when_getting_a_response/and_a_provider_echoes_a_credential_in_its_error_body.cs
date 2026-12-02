// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Microsoft.Extensions.AI;

namespace Cratis.AI.Conversations.for_PooledChatClient.when_getting_a_response;

public class and_a_provider_echoes_a_credential_in_its_error_body : given.a_pooled_chat_client
{
    const string Echo = "synthetic-credential-to-be-redacted";

    [Theory]
    [InlineData(AIProviderType.Anthropic)]
    [InlineData(AIProviderType.OpenAI)]
    async Task should_report_the_status_without_disclosing_the_credential(AIProviderType vendor)
    {
        var provider = AIProviderId.New();
        AgentNamesProvider(provider);
        ProviderIs(provider, vendor);
        var factory = new AIChatClientFactory(() => new HttpClient(new EchoingHandler()), _ => true, Substitute.For<IClaudeCodeStreamingProcess>());
        _factory.Create(Arg.Is<ConfiguredAIProvider>(configured => configured.Type == vendor), Arg.Any<ModelName>())
            .Returns(_ => Task.FromResult<IChatClient?>(factory.Create(vendor, Echo, null, "fixture-model")!.Value.Client));

        var failure = (AIChatClientUnavailable)(await Catch.Exception(() => _client.GetResponseAsync([new(ChatRole.User, "Hello")])))!;

        failure.Reason.Contains(" 401", StringComparison.Ordinal).ShouldBeTrue();
        failure.ToString().Contains(Echo, StringComparison.Ordinal).ShouldBeFalse();
        Logged.Contains(" 401", StringComparison.Ordinal).ShouldBeTrue();
        Logged.Contains(Echo, StringComparison.Ordinal).ShouldBeFalse();
    }

    sealed class EchoingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent($$$"""{"error":{"type":"authentication_error","message":"{{{Echo}}}"}}""", null, "application/json")
            });
    }
}

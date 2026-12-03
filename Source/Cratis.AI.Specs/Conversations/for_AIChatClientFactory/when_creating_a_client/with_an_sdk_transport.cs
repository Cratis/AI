// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;

namespace Cratis.AI.Conversations.for_AIChatClientFactory.when_creating_a_client;

public class with_an_sdk_transport : Specification
{
    [Theory]
    [InlineData(AIProviderType.Anthropic, null)]
    [InlineData(AIProviderType.OpenAI, null)]
    [InlineData(AIProviderType.AzureOpenAI, "https://azure.test")]
    [InlineData(AIProviderType.OpenAICompatible, "https://compatible.test")]
    public void should_leave_request_deadlines_to_the_sdk(AIProviderType type, string? endpoint)
    {
        using var http = new HttpClient(Substitute.For<HttpMessageHandler>());
        var factory = new AIChatClientFactory(() => http, _ => false, Substitute.For<IClaudeCodeStreamingProcess>());

        using var client = factory.Create(type, "fixture-key", endpoint is null ? null : new AIProviderEndpoint(endpoint), "fixture-model")!.Value.Client;

        http.Timeout.ShouldEqual(Timeout.InfiniteTimeSpan);
    }
}

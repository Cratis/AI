// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.OpenAI;

namespace Cratis.AI.Conversations.for_ProviderChatClientFactory;

public class when_a_credential_is_not_bound_to_the_sdk_destination : Specification
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_not_open_a_chat_client(bool subscription)
    {
        var id = AIProviderId.New();
        var provider = subscription
            ? new ConfiguredAIProvider(id, AIProviderType.OpenAI, new OpenAISubscriptionCredential("synthetic", "refresh", 84, "account").ToApiKey()).AsBound()
            : new ConfiguredAIProvider(id, AIProviderType.OpenAICompatible, "synthetic") { Endpoint = "https://gateway.test" };
        var openTransport = Substitute.For<Func<HttpClient>>();
        var factory = new ProviderChatClientFactory(new AIChatClientFactory(openTransport, _ => true, Substitute.For<IClaudeCodeStreamingProcess>()));

        var client = await factory.Create(provider, "model");

        client.ShouldBeNull();
        openTransport.DidNotReceive().Invoke();
    }
}

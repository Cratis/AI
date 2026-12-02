// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Anthropic.Exceptions;
using Cratis.AI.Providers;
using Microsoft.Extensions.AI;

namespace Cratis.AI.Conversations.for_PooledChatClient.when_streaming_a_response;

public class and_a_provider_reports_an_error_after_the_first_update : given.a_pooled_chat_client
{
    const string Echo = "synthetic-credential-in-stream-error";
    Exception? _failure;
    int _updates;

    void Establish()
    {
        var provider = AIProviderId.New();
        AgentNamesProvider(provider);
        ProviderIs(provider, AIProviderType.Anthropic);
        _anthropicChat.GetStreamingResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions>(), Arg.Any<CancellationToken>())
            .Returns(_ => Updates());
    }

    async Task Because() => _failure = await Catch.Exception(async () =>
    {
        await foreach (var _ in _client.GetStreamingResponseAsync([new(ChatRole.User, "Hello")]))
        {
            _updates++;
        }
    });

    [Fact] void should_surface_the_update_before_reporting_the_failure() => _updates.ShouldEqual(1);
    [Fact] void should_report_that_the_provider_failed() => _failure.ShouldBeOfExactType<AIChatClientUnavailable>();
    [Fact] void should_not_disclose_the_credential_to_the_caller() => _failure!.ToString().Contains(Echo, StringComparison.Ordinal).ShouldBeFalse();
    [Fact] void should_not_log_the_credential() => Logged.Contains(Echo, StringComparison.Ordinal).ShouldBeFalse();

    static async IAsyncEnumerable<ChatResponseUpdate> Updates()
    {
        yield return new ChatResponseUpdate(ChatRole.Assistant, "Hello");
        await Task.Yield();
        throw new AnthropicSseException(Echo);
    }
}

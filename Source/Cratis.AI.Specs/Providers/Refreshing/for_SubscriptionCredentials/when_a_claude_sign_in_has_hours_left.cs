// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Abstractions;
using Cratis.AI.Providers.Anthropic;

namespace Cratis.AI.Providers.Refreshing.for_SubscriptionCredentials;

/// <summary>
/// A worker is given only the access token of a Claude sign-in, so the sign-in is refreshed while the
/// token still has hours to run - two hours is well outside the general half-hour margin but too
/// little for a long session. Anthropic rotates the refresh token, so the replacement is recorded
/// before it is handed out.
/// </summary>
public class when_a_claude_sign_in_has_hours_left : given.all_dependencies
{
    static readonly ClaudeSubscriptionCredential _refreshed = new("sk-ant-oat01-new", "rotated-refresh", DateTimeOffset.UtcNow.AddHours(8).ToUnixTimeMilliseconds());

    AIProviderApiKey? _result;
    ClaudeSubscriptionCredentialRefreshed Recorded => _published.OfType<ClaudeSubscriptionCredentialRefreshed>().Single();

    void Establish()
    {
        _type = AIProviderType.Anthropic;
        _claude.Refresh(Arg.Any<ClaudeSubscriptionCredential>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<ClaudeSubscriptionCredential?>(_refreshed));
    }

    async Task Because() => _result = await EnsureCurrent(
        new ClaudeSubscriptionCredential("sk-ant-oat01-old", "refresh", _now.AddHours(2).ToUnixTimeMilliseconds()).ToApiKey());

    [Fact]
    void should_spend_the_stored_refresh_token() =>
        _claude.Received(1).Refresh(Arg.Is<ClaudeSubscriptionCredential>(_ => _.Refresh == "refresh"), Arg.Any<CancellationToken>());

    [Fact] void should_hand_back_the_refreshed_sign_in() => AnthropicCredential.Normalize(_result!).Value.ShouldEqual("sk-ant-oat01-new");
    [Fact] void should_record_the_rotated_refresh_token() => ClaudeSubscriptionCredential.TryParse(Recorded.ApiKey)!.Refresh.ShouldEqual("rotated-refresh");
    [Fact] void should_record_exactly_what_it_hands_out() => Recorded.ApiKey.ShouldEqual(_result);
    [Fact] void should_tell_the_provider_list_when_it_runs_out() => _published.OfType<ClaudeSubscriptionCredentialConfigured>().Single().ExpiresAt.ShouldEqual(_refreshed.ExpiresAt);
    [Fact] void should_not_ask_openai() => _tokens.DidNotReceive().Refresh(Arg.Any<OpenAI.OpenAISubscriptionCredential>(), Arg.Any<CancellationToken>());
    [Fact] void should_not_raise_an_alert() => _alerts.DidNotReceive().Raise(Arg.Any<AIAlert>());
}

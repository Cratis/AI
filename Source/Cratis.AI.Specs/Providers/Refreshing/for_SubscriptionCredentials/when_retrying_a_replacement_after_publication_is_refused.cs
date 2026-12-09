// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.OpenAI;

namespace Cratis.AI.Providers.Refreshing.for_SubscriptionCredentials;

public class when_retrying_a_replacement_after_publication_is_refused : given.all_dependencies
{
    readonly OpenAISubscriptionCredential _replacement = new("replacement", "successor", _now.AddHours(8).ToUnixTimeMilliseconds(), "acct");
    AIProviderApiKey? _first;
    AIProviderApiKey? _retried;

    void Establish()
    {
        _refused = true;
        _tokens.Refresh(Arg.Any<OpenAISubscriptionCredential>(), Arg.Any<CancellationToken>()).Returns(_replacement);
    }

    async Task Because()
    {
        _first = await EnsureCurrent(_current);
        _refused = false;
        using var restarted = Restart();
        _retried = await restarted.EnsureCurrent(_provider, _current);
    }

    [Fact]
    void should_recover_and_publish_the_same_replacement_without_another_exchange()
    {
        _first.ShouldBeNull();
        _retried.ShouldEqual(_replacement.ToApiKey());
        _published.OfType<OpenAISubscriptionCredentialRefreshed>().Single().ApiKey.ShouldEqual(_retried);
        _tokens.Received(1).Refresh(Arg.Any<OpenAISubscriptionCredential>(), Arg.Any<CancellationToken>());
    }
}

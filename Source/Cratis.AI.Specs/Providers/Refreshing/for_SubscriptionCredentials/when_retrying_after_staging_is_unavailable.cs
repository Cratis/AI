// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.OpenAI;

namespace Cratis.AI.Providers.Refreshing.for_SubscriptionCredentials;

public class when_retrying_after_staging_is_unavailable : given.all_dependencies
{
    readonly OpenAISubscriptionCredential _replacement = new("replacement", "successor", _now.AddHours(8).ToUnixTimeMilliseconds(), "acct");
    AIProviderApiKey? _first;
    AIProviderApiKey? _retried;

    void Establish()
    {
        _storageUnavailable = true;
        _tokens.Refresh(Arg.Any<OpenAISubscriptionCredential>(), Arg.Any<CancellationToken>()).Returns(_replacement);
    }

    async Task Because()
    {
        _first = await EnsureCurrent(_current);
        _storageUnavailable = false;
        _retried = await EnsureCurrent(_current);
    }

    [Fact]
    void should_retry_the_exchange_result_instead_of_spending_the_retired_refresh_token_again()
    {
        _first.ShouldBeNull();
        _retried.ShouldEqual(_replacement.ToApiKey());
        _tokens.Received(1).Refresh(Arg.Any<OpenAISubscriptionCredential>(), Arg.Any<CancellationToken>());
    }
}

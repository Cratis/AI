// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.OpenAI;

namespace Cratis.AI.Providers.Refreshing.for_SubscriptionCredentials;

public class when_the_provider_changes_during_exchange : given.all_dependencies
{
    AIProviderApiKey? _result;

    void Establish() =>
        _tokens.Refresh(Arg.Any<OpenAISubscriptionCredential>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _revision = _revision.Next();
            return Task.FromResult<OpenAISubscriptionCredential?>(new("replacement", "successor", _now.AddHours(8).ToUnixTimeMilliseconds(), "acct"));
        });

    async Task Because() => _result = await EnsureCurrent(_current);

    [Fact]
    void should_not_publish_or_use_the_stale_replacement()
    {
        _result.ShouldBeNull();
        _staged.ShouldBeEmpty();
        _published.ShouldBeEmpty();
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.OpenAI;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Providers.Refreshing.for_SubscriptionCredentials;

public class when_refreshing_without_an_http_request : given.all_dependencies
{
    readonly OpenAISubscriptionCredential _replacement = new("replacement", "successor", _now.AddHours(8).ToUnixTimeMilliseconds(), "acct");
    AIProviderApiKey? _result;

    void Establish() => _tokens.Refresh(Arg.Any<OpenAISubscriptionCredential>(), Arg.Any<CancellationToken>()).Returns(_replacement);

    async Task Because()
    {
        await using var services = BuildServices();
        var credentials = services.GetRequiredService<ISubscriptionCredentials>();
        _result = await credentials.EnsureCurrent(_provider, _current);
    }

    [Fact] void should_return_the_refreshed_credential() => _result.ShouldEqual(_replacement.ToApiKey());
    [Fact] void should_record_the_refreshed_credential() => _published.OfType<OpenAISubscriptionCredentialRefreshed>().Single().ApiKey.ShouldEqual(_replacement.ToApiKey());
}

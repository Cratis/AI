// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.OpenAI;

namespace Cratis.AI.Providers.Refreshing.for_SubscriptionCredentials;

public class when_the_supplied_credential_has_already_been_rotated : given.all_dependencies
{
    readonly AIProviderApiKey _active = CredentialExpiringIn(TimeSpan.FromHours(8));
    AIProviderApiKey? _result;

    void Establish() => _current = _active;

    async Task Because() => _result = await _credentials.EnsureCurrent(_provider, CredentialExpiringIn(TimeSpan.FromMinutes(1)));

    [Fact]
    void should_use_the_current_credential_without_an_exchange()
    {
        _result.ShouldEqual(_active);
        _tokens.DidNotReceive().Refresh(Arg.Any<OpenAISubscriptionCredential>(), Arg.Any<CancellationToken>());
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn.for_ClaudeSubscriptionSignIns.when_completing;

public class and_the_offer_has_expired : given.a_sign_in_in_progress
{
    Result<ClaudeSubscriptionCredential, string> _result = null!;

    void Establish() => _clock.Now += ClaudeSubscriptionSignIns.OfferLifetime + TimeSpan.FromSeconds(1);

    async Task Because() => _result = await _signIns.Complete(_provider, "the-code#the-state");

    [Fact] void should_ask_for_another_sign_in() => ErrorOf(_result).ShouldContain("Start another one");
    [Fact] void should_not_ask_anthropic() => _tokens.DidNotReceive().CompleteSignIn(Arg.Any<ClaudeAuthorization>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
}

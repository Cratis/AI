// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;

namespace Cratis.AI.Providers.SigningIn.for_CompleteClaudeSubscriptionSignIn.when_handling;

public class and_the_offer_has_expired : given.a_provider_waiting_on_a_sign_in
{
    void Establish() => _clock.Now = _expiresAt;

    Task Because() => Complete("the-code#the-state");

    [Fact] void should_ask_for_another_sign_in() => Error.ShouldContain("Start another one");
    [Fact] void should_not_ask_anthropic() => _tokens.DidNotReceive().CompleteSignIn(Arg.Any<ClaudeAuthorization>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
}

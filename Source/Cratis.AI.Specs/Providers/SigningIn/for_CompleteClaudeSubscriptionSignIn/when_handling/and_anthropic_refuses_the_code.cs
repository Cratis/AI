// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.SigningIn.for_CompleteClaudeSubscriptionSignIn.when_handling;

public class and_anthropic_refuses_the_code : given.a_provider_waiting_on_a_sign_in
{
    Task Because() => Complete("a-used-code#the-state");

    [Fact] void should_say_anthropic_did_not_accept_it() => Error.ShouldContain("did not accept");
    [Fact] void should_record_nothing() => Events.ShouldBeEmpty();
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;

namespace Cratis.AI.Providers.SigningIn.for_CompleteClaudeSubscriptionSignIn.when_handling;

public class and_the_code_belongs_to_another_sign_in : given.a_provider_waiting_on_a_sign_in
{
    Task Because() => Complete("the-code#an-earlier-state");

    [Fact] void should_say_the_code_is_for_another_sign_in() => Error.ShouldContain("different sign-in");
    [Fact] void should_not_ask_anthropic() => _tokens.DidNotReceive().CompleteSignIn(Arg.Any<ClaudeAuthorization>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
}

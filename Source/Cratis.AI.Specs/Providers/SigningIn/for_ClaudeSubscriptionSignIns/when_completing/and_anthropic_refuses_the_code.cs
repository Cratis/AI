// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn.for_ClaudeSubscriptionSignIns.when_completing;

public class and_anthropic_refuses_the_code : given.a_sign_in_in_progress
{
    Result<ClaudeSubscriptionCredential, string> _result = null!;

    async Task Because() => _result = await _signIns.Complete(_provider, "https://platform.claude.com/oauth/code/callback?code=a-stale-code&state=the-state");

    [Fact] void should_say_anthropic_did_not_accept_it() => ErrorOf(_result).ShouldContain("did not accept");
    [Fact] void should_redeem_the_code_from_the_address() => _tokens.Received(1).CompleteSignIn(_authorization, "a-stale-code", Arg.Any<CancellationToken>());
}

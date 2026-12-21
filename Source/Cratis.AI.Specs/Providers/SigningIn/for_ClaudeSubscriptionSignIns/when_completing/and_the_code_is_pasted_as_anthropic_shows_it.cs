// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn.for_ClaudeSubscriptionSignIns.when_completing;

/// <summary>
/// Anthropic shows <c>code#state</c>; the code is redeemed with the verifier only this server holds.
/// </summary>
public class and_the_code_is_pasted_as_anthropic_shows_it : given.a_sign_in_in_progress
{
    Result<ClaudeSubscriptionCredential, string> _result = null!;
    Result<ClaudeSubscriptionCredential, string> _again = null!;

    async Task Because()
    {
        _result = await _signIns.Complete(_provider, " the-code#the-state ");
        _again = await _signIns.Complete(_provider, "the-code#the-state");
    }

    [Fact] void should_answer_the_credential() => _result.TryGetResult(out _).ShouldBeTrue();
    [Fact] void should_redeem_the_code_alone() => _tokens.Received(1).CompleteSignIn(_authorization, "the-code", Arg.Any<CancellationToken>());
    [Fact] void should_not_redeem_the_same_sign_in_twice() => ErrorOf(_again).ShouldContain("no sign-in waiting");
    [Fact] void should_offer_the_address_to_sign_in_at() => _offer.AuthorizationUrl.ShouldEqual(_authorization.AuthorizationUrl);
}

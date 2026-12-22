// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.Refreshing;

namespace Cratis.AI.Providers.SigningIn.for_CompleteClaudeSubscriptionSignIn.when_handling;

/// <summary>
/// Anthropic shows <c>code#state</c>; the code is redeemed with the verifier the recorded offer holds, so it does not
/// matter which replica made the offer.
/// </summary>
public class and_the_code_is_pasted_as_anthropic_shows_it : given.a_provider_waiting_on_a_sign_in
{
    Task Because() => Complete(" the-code#the-state ");

    [Fact] void should_redeem_the_code_alone() => _tokens.Received(1).CompleteSignIn(Arg.Any<ClaudeAuthorization>(), "the-code", Arg.Any<CancellationToken>());
    [Fact] void should_record_the_credential() => Events.OfType<ClaudeSubscriptionSignedIn>().Single().ApiKey.ShouldEqual(_credential.ToApiKey());
    [Fact] void should_record_when_it_runs_out() => Events.OfType<ClaudeSubscriptionCredentialConfigured>().Single().ExpiresAt.ShouldEqual(_credential.ExpiresAt);
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn.for_StartClaudeSubscriptionSignIn.when_handling;

/// <summary>
/// The offer is recorded rather than held in the process, so any replica can redeem the code it leads to.
/// </summary>
public class and_the_provider_is_anthropic : Specification
{
    static readonly DateTimeOffset _now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    static readonly ClaudeAuthorization _authorization = new("https://claude.ai/oauth/authorize?state=the-state", "the-state", "the-verifier");
    readonly AIProviderId _provider = AIProviderId.New();
    readonly IClaudeSubscriptionTokens _tokens = Substitute.For<IClaudeSubscriptionTokens>();
    readonly TimeProvider _clock = Substitute.For<TimeProvider>();
    (ClaudeSubscriptionSignInOffer Offer, ClaudeSubscriptionSignInOffered Offered) _started;

    void Establish()
    {
        _tokens.BeginSignIn().Returns(_authorization);
        _clock.GetUtcNow().Returns(_now);
    }

    void Because() =>
        new StartClaudeSubscriptionSignIn(_provider)
            .Handle(new ConfiguredAIProvider(_provider, AIProviderType.Anthropic, string.Empty), _tokens, _clock)
            .TryGetResult(out _started);

    [Fact] void should_offer_the_address_to_sign_in_at() => _started.Offer.AuthorizationUrl.ShouldEqual(_authorization.AuthorizationUrl);
    [Fact] void should_record_the_verifier() => _started.Offered.Verifier.Value.ShouldEqual("the-verifier");
    [Fact] void should_record_the_state() => _started.Offered.State.ShouldEqual("the-state");
    [Fact] void should_expire_the_offer_after_its_lifetime() => _started.Offered.ExpiresAt.ShouldEqual(_now + StartClaudeSubscriptionSignIn.OfferLifetime);
}

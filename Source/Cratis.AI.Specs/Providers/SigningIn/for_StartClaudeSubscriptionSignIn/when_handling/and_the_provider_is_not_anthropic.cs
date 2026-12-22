// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.Arc.Validation;
using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn.for_StartClaudeSubscriptionSignIn.when_handling;

public class and_the_provider_is_not_anthropic : Specification
{
    readonly IClaudeSubscriptionTokens _tokens = Substitute.For<IClaudeSubscriptionTokens>();
    Result<(ClaudeSubscriptionSignInOffer, ClaudeSubscriptionSignInOffered), ValidationResult> _result;

    void Because()
    {
        var provider = AIProviderId.New();
        _result = new StartClaudeSubscriptionSignIn(provider)
            .Handle(new ConfiguredAIProvider(provider, AIProviderType.OpenAI, "sk-openai"), _tokens, TimeProvider.System);
    }

    [Fact] void should_refuse() => _result.IsSuccess.ShouldBeFalse();
    [Fact] void should_not_begin_a_sign_in() => _tokens.DidNotReceive().BeginSignIn();
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn.for_CompleteClaudeSubscriptionSignIn.when_handling;

public class and_the_provider_is_not_anthropic : Specification
{
    readonly IClaudeSubscriptionSignIns _signIns = Substitute.For<IClaudeSubscriptionSignIns>();
    Result<IEnumerable<object>, Cratis.Arc.Validation.ValidationResult> _result;

    async Task Because() =>
        _result = await new CompleteClaudeSubscriptionSignIn(AIProviderId.New(), "the-code")
            .Handle(new ConfiguredAIProvider(AIProviderId.New(), AIProviderType.OpenAI, "sk-openai"), _signIns);

    [Fact] void should_refuse() => _result.IsSuccess.ShouldBeFalse();
    [Fact] void should_not_redeem_the_code() => _signIns.DidNotReceive().Complete(Arg.Any<AIProviderId>(), Arg.Any<string>());
}

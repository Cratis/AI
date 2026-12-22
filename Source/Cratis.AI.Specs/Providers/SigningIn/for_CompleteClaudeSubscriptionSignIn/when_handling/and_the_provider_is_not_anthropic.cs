// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;

namespace Cratis.AI.Providers.SigningIn.for_CompleteClaudeSubscriptionSignIn.when_handling;

public class and_the_provider_is_not_anthropic : given.a_provider_waiting_on_a_sign_in
{
    void Establish() => _current = new ConfiguredAIProvider(_provider, AIProviderType.OpenAI, "sk-openai");

    Task Because() => Complete("the-code#the-state");

    [Fact] void should_refuse() => _result.IsSuccess.ShouldBeFalse();
    [Fact] void should_not_redeem_the_code() => _tokens.DidNotReceive().CompleteSignIn(Arg.Any<ClaudeAuthorization>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
}

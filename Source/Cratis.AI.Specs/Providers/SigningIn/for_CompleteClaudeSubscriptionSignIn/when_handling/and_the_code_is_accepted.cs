// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.Refreshing;
using Cratis.Monads;

namespace Cratis.AI.Providers.SigningIn.for_CompleteClaudeSubscriptionSignIn.when_handling;

public class and_the_code_is_accepted : Specification
{
    static readonly AIProviderId _provider = AIProviderId.New();
    static readonly ClaudeSubscriptionCredential _credential = new("sk-ant-oat01-access", "sk-ant-ort01-refresh", 1_800_000_000_000);
    readonly IClaudeSubscriptionSignIns _signIns = Substitute.For<IClaudeSubscriptionSignIns>();
    IEnumerable<object> _events = [];

    void Establish() =>
        _signIns.Complete(_provider, "the-code#the-state").Returns(Result<ClaudeSubscriptionCredential, string>.Success(_credential));

    async Task Because() =>
        (await new CompleteClaudeSubscriptionSignIn(_provider, "the-code#the-state")
            .Handle(new ConfiguredAIProvider(_provider, AIProviderType.Anthropic, "sk-ant-oat01-setup"), _signIns))
            .TryGetResult(out _events);

    [Fact] void should_record_the_credential() => _events.OfType<ClaudeSubscriptionSignedIn>().Single().ApiKey.ShouldEqual(_credential.ToApiKey());
    [Fact] void should_record_when_it_runs_out() => _events.OfType<ClaudeSubscriptionCredentialConfigured>().Single().ExpiresAt.ShouldEqual(_credential.ExpiresAt);
}

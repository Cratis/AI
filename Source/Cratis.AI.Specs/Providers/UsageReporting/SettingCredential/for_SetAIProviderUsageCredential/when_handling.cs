// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.AI.Providers.UsageReporting.SettingCredential.for_SetAIProviderUsageCredential;

public class when_handling : Specification
{
    static readonly AIProviderId _id = AIProviderId.New();
    static readonly AIProviderApiKey _usageApiKey = new("sk-ant-admin01-test");

    ConfiguredAIProvider _current;
    Result<EventsWithConcurrencyScopes, Cratis.Arc.Validation.ValidationResult> _result;

    void Establish()
    {
        _current = new ConfiguredAIProvider(_id, AIProviderType.Anthropic, "completions-key").AsBound();
    }

    async Task Because() => _result = await new SetAIProviderUsageCredential(_id, _usageApiKey).Handle(BoundCredentialFixtures.Store(_current), BoundCredentialFixtures.Policy());

    [Fact] void should_succeed() => _result.IsSuccess.ShouldBeTrue();

    [Fact]
    void should_protect_the_usage_key()
    {
        _result.TryGetResult(out var response).ShouldBeTrue();
        var @event = response.Events.Select(entry => entry.Event).OfType<AIProviderUsageCredentialSet>().Single();
        @event.UsageApiKey.Value.ShouldEqual(_usageApiKey.Value);
    }
}

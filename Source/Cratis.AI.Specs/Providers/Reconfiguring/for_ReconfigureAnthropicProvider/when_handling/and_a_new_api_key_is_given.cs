// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.AI.Providers.Reconfiguring.for_ReconfigureAnthropicProvider.when_handling;

public class and_a_new_api_key_is_given : Specification
{
    static readonly AIProviderId _providerId = AIProviderId.New();
    static readonly AIProviderApiKey _newApiKey = new("sk-ant-new");

    ConfiguredAIProvider _current;
    Result<EventsWithConcurrencyScopes, Cratis.Arc.Validation.ValidationResult> _result;

    void Establish()
    {
        _current = new ConfiguredAIProvider(_providerId, AIProviderType.Anthropic, new AIProviderApiKey("old")).AsBound();
    }

    async Task Because() => _result = await new ReconfigureAnthropicProvider(_providerId, _newApiKey).Handle(BoundCredentialFixtures.Store(_current), BoundCredentialFixtures.Policy());

    [Fact] void should_succeed() => _result.IsSuccess.ShouldBeTrue();

    [Fact]
    void should_protect_the_new_key()
    {
        _result.TryGetResult(out var response).ShouldBeTrue();
        var evt = response.Events.Select(entry => entry.Event).OfType<AnthropicProviderReconfigured>().Single();
        evt.ApiKey.Value.ShouldEqual(_newApiKey.Value);
    }
}

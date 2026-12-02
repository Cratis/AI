// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.AI.Providers.Reconfiguring.for_ReconfigureAnthropicProvider.when_handling;

/// <summary>
/// A blank API key keeps whatever is already recorded, rather than clearing it or re-protecting an
/// empty value - the same idiom every vendor's Reconfigure command follows.
/// </summary>
public class and_the_api_key_is_left_blank : Specification
{
    static readonly AIProviderId _providerId = AIProviderId.New();
    static readonly AIProviderApiKey _existingApiKey = new("sk-ant-existing");

    ConfiguredAIProvider _current;
    Result<EventsWithConcurrencyScopes, Cratis.Arc.Validation.ValidationResult> _result;

    void Establish()
    {
        _current = new ConfiguredAIProvider(_providerId, AIProviderType.Anthropic, _existingApiKey).AsBound();
    }

    async Task Because() => _result = await new ReconfigureAnthropicProvider(_providerId, AIProviderApiKey.NotSet).Handle(BoundCredentialFixtures.Store(_current), BoundCredentialFixtures.Policy());

    [Fact]
    void should_keep_the_existing_key()
    {
        _result.TryGetResult(out var response).ShouldBeTrue();
        var evt = response.Events.Select(entry => entry.Event).OfType<AnthropicProviderReconfigured>().Single();
        evt.ApiKey.ShouldEqual(_existingApiKey);
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using CratisAIAdding = Cratis.AI.Providers.Adding;

namespace Cratis.AI.Providers.Listing.for_AIProvider.when_projecting;

public class and_a_claude_subscription_provider_is_added : Specification
{
    static readonly AIProviderId _id = AIProviderId.New();

    ReadModelScenario<AIProvider> _scenario;

    void Establish() => _scenario = new();

    async Task Because() =>
        await _scenario.Given
            .ForEventSource(_id)
            .Events(new CratisAIAdding.ClaudeSubscriptionProviderAdded("Team plan", 2));

    [Fact] void should_hold_the_name() => _scenario.Instance.Name.ShouldEqual(new AIProviderName("Team plan"));
    [Fact] void should_be_an_anthropic_provider() => _scenario.Instance.Type.ShouldEqual(AIProviderType.Anthropic);
    [Fact] void should_hold_the_concurrency_limit() => _scenario.Instance.MaxConcurrentJobs.ShouldEqual(new MaxConcurrentJobs(2));
    [Fact] void should_not_yet_be_connected_to_a_subscription() => _scenario.Instance.IsSubscription.ShouldBeFalse();
}

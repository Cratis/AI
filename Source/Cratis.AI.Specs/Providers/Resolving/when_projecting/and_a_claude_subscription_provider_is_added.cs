// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using CratisAIAdding = Cratis.AI.Providers.Adding;

namespace Cratis.AI.Providers.when_projecting;

/// <summary>
/// A provider added for a Claude subscription holds no credential until the sign-in produces one.
/// </summary>
public class and_a_claude_subscription_provider_is_added : Specification
{
    readonly AIProviderId _id = AIProviderId.New();
    ReadModelScenario<ConfiguredAIProvider> _scenario;

    void Establish() => _scenario = new();

    async Task Because() =>
        await _scenario.Given
            .ForEventSource(_id)
            .Events(new CratisAIAdding.ClaudeSubscriptionProviderAdded("Team plan", 2));

    [Fact] void should_be_anthropic() => _scenario.Instance.Type.ShouldEqual(AIProviderType.Anthropic);
    [Fact] void should_hold_no_credential() => _scenario.Instance.ApiKey.ShouldEqual(AIProviderApiKey.NotSet);
    [Fact] void should_hold_the_concurrency_limit() => _scenario.Instance.MaxConcurrentJobs.ShouldEqual(new MaxConcurrentJobs(2));
}

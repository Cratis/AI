// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Adding;
using Cratis.AI.Providers.SettingTierModels;

namespace Cratis.AI.Providers.Reconfiguring.for_ReconfigureOpenAICompatibleProvider;

public class when_binding_a_credential : Specification
{
    [Theory]
    [InlineData("https://EXAMPLE.test:443/path", "", true, true)]
    [InlineData("https://other.test", "", true, false)]
    [InlineData("http://example.test", "", true, false)]
    [InlineData("https://example.test:444", "", true, false)]
    [InlineData("https://other.test", "replacement", false, false)]
    [InlineData("https://other.test", "replacement", true, true)]
    async Task should_require_a_new_key_for_a_different_origin_and_policy_approval(
        string endpoint, string key, bool approved, bool accepted)
    {
        var id = AIProviderId.New();
        var current = new ConfiguredAIProvider(id, AIProviderType.OpenAICompatible, "original") { Endpoint = "https://example.test" }.AsBound();
        var result = await new ReconfigureOpenAICompatibleProvider(id, endpoint, key)
            .Handle(BoundCredentialFixtures.Store(current), BoundCredentialFixtures.Policy(_ => approved));

        result.IsSuccess.ShouldEqual(accepted);
        if (result.TryGetResult(out var batch))
        {
            batch.ConcurrencyScopes[(EventSourceId)id].SequenceNumber.ShouldEqual(new EventSequenceNumber(17));
            var scenario = new ReadModelScenario<ConfiguredAIProvider>();
            await scenario.Given.ForEventSource(id).Events(new OpenAICompatibleProviderAdded("gateway", current.Endpoint, "original", MaxConcurrentJobs.NotSet));
            await scenario.Given.ForEventSource(id).Events(new AIProviderTierModelsSet(new("fast", "balanced", "powerful", "premier")));
            await scenario.Given.ForEventSource(id).Events(batch.Events.Select(entry => entry.Event).ToArray());
            scenario.Instance!.ApiKey.Value.ShouldEqual(key.Length == 0 ? "original" : key);
            scenario.Instance.TierModels.Balanced.ShouldEqual((ModelName)"balanced");
            var moved = scenario.Instance with { Endpoint = "https://another.test" };
            moved.CanUseCredential.ShouldBeFalse();
        }
    }
}

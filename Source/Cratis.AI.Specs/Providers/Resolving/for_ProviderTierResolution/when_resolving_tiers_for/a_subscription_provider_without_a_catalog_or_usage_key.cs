// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;

namespace Cratis.AI.Providers.Resolving.for_ProviderTierResolution.when_resolving_tiers_for;

public class a_subscription_provider_without_a_catalog_or_usage_key : Specification
{
    readonly AIProviderId _providerId = AIProviderId.New();
    IEventStore _eventStore;
    ProviderTierResolution[] _rows;

    void Establish()
    {
        _eventStore = Substitute.For<IEventStore>();
        var readModels = Substitute.For<IReadModels>();
        _eventStore.ReadModels.Returns(readModels);
        readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)_providerId).Returns(new ConfiguredAIProvider(_providerId, AIProviderType.Anthropic, "sk-ant-oat-fake-completion-token")
        {
            TierModels = new(ModelName.NotSet, "hand-named-model", ModelName.NotSet, ModelName.NotSet)
        });
    }

    async Task Because() => _rows = (await ProviderTierResolution.ResolveTiersFor(_providerId, _eventStore)).ToArray();

    [Fact] void should_not_label_the_hand_named_model_as_listed_with_a_usage_key() => _rows.Single(row => row.Tier == ModelTier.Balanced).Reason.ShouldNotContain("may not be usable with the configured credential");
}

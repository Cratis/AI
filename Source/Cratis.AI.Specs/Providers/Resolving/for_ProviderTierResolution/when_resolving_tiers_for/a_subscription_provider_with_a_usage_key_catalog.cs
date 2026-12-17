// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;

namespace Cratis.AI.Providers.Resolving.for_ProviderTierResolution.when_resolving_tiers_for;

public class a_subscription_provider_with_a_usage_key_catalog : Specification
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
            UsageApiKey = "sk-ant-admin-fake-usage-token",
            AvailableModels = [new("claude-haiku-4-5"), new("claude-sonnet-4-5"), new("claude-opus-4-5"), new("claude-fable-5-1")],
            ModelsDiscoveredAt = new(2026, 9, 24, 12, 0, 0, TimeSpan.Zero)
        });
    }

    async Task Because() => _rows = (await ProviderTierResolution.ResolveTiersFor(_providerId, _eventStore)).ToArray();

    [Fact] void should_still_derive_from_the_catalog() => _rows.ShouldEachConformTo(row => row.Source == TierModelSource.Derived);
    [Fact] void should_say_the_model_is_not_verified_for_the_subscription_token() => _rows.ShouldEachConformTo(row => row.Reason.Contains("not verified for the subscription token"));
    [Fact] void should_not_expose_the_credentials() => _rows.ShouldEachConformTo(row => !row.Reason.Contains("fake-completion-token") && !row.Reason.Contains("fake-usage-token"));
}

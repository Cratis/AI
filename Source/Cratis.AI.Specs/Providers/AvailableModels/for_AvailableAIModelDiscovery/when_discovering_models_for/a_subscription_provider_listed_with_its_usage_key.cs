// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;

namespace Cratis.AI.Providers.AvailableModels.for_AvailableAIModelDiscovery.when_discovering_models_for;

public class a_subscription_provider_listed_with_its_usage_key : Specification
{
    readonly AIProviderId _providerId = AIProviderId.New();
    IEventStore _eventStore;
    AvailableAIModelDiscovery[] _rows;

    void Establish()
    {
        _eventStore = Substitute.For<IEventStore>();
        var readModels = Substitute.For<IReadModels>();
        _eventStore.ReadModels.Returns(readModels);
        readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)_providerId).Returns(new ConfiguredAIProvider(_providerId, AIProviderType.Anthropic, "sk-ant-oat-fake-completion-token")
        {
            UsageApiKey = "sk-ant-admin-fake-usage-token",
            AvailableModels = [new("claude-sonnet-4-5")],
            ModelsDiscoveredAt = new(2026, 9, 24, 12, 0, 0, TimeSpan.Zero)
        });
    }

    async Task Because() => _rows = (await AvailableAIModelDiscovery.DiscoverModelsFor(_providerId, _eventStore)).ToArray();

    [Fact] void should_mark_rows_as_listed_with_another_credential() => _rows.ShouldEachConformTo(row => row.Usability == ModelUsability.ListedWithOtherCredential);
    [Fact] void should_not_contain_either_credential_in_any_row() => _rows.ShouldEachConformTo(row => !row.ToString().Contains("fake-completion-token") && !row.ToString().Contains("fake-usage-token"));
}

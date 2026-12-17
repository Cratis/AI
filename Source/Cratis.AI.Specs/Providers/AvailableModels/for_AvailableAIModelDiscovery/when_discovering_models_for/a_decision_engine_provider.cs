// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;

namespace Cratis.AI.Providers.AvailableModels.for_AvailableAIModelDiscovery.when_discovering_models_for;

public class a_decision_engine_provider : Specification
{
    readonly AIProviderId _providerId = AIProviderId.New();
    IEventStore _eventStore;
    AvailableAIModelDiscovery[] _rows;

    void Establish()
    {
        _eventStore = Substitute.For<IEventStore>();
        var readModels = Substitute.For<IReadModels>();
        _eventStore.ReadModels.Returns(readModels);
        readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)_providerId).Returns(new ConfiguredAIProvider(_providerId, AIProviderType.DecisionEngine, "fake-test-token")
        {
            AvailableModels = [new("small-open-model")]
        });
    }

    async Task Because() => _rows = (await AvailableAIModelDiscovery.DiscoverModelsFor(_providerId, _eventStore)).ToArray();

    [Fact] void should_declare_capabilities_by_provider_type() => _rows.ShouldEachConformTo(row => row.CapabilitySource == ModelCapabilitySource.DeclaredByProviderType);
    [Fact] void should_report_only_the_decision_capability() => _rows.Single().Capabilities.ShouldContainOnly(AIModelCapability.Decision);
}

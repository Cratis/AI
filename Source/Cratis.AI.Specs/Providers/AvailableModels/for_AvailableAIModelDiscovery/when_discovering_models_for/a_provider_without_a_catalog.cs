// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;

namespace Cratis.AI.Providers.AvailableModels.for_AvailableAIModelDiscovery.when_discovering_models_for;

public class a_provider_without_a_catalog : Specification
{
    readonly AIProviderId _providerId = AIProviderId.New();
    IEventStore _eventStore;
    AvailableAIModelDiscovery[] _rows;

    void Establish()
    {
        _eventStore = Substitute.For<IEventStore>();
        var readModels = Substitute.For<IReadModels>();
        _eventStore.ReadModels.Returns(readModels);
        readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)_providerId).Returns(new ConfiguredAIProvider(_providerId, AIProviderType.OpenAICodex, "test-token")
        {
            ModelDiscoveryFailure = "This provider publishes no catalog."
        });
    }

    async Task Because() => _rows = (await AvailableAIModelDiscovery.DiscoverModelsFor(_providerId, _eventStore)).ToArray();

    [Fact] void should_return_a_sentinel_marked_not_applicable() => _rows.Single().Usability.ShouldEqual(ModelUsability.NotApplicable);
}

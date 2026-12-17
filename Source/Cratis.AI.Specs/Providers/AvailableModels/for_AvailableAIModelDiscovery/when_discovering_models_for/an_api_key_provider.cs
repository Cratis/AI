// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;

namespace Cratis.AI.Providers.AvailableModels.for_AvailableAIModelDiscovery.when_discovering_models_for;

public class an_api_key_provider : Specification
{
    readonly AIProviderId _providerId = AIProviderId.New();
    IEventStore _eventStore;
    AvailableAIModelDiscovery[] _rows;

    void Establish()
    {
        _eventStore = Substitute.For<IEventStore>();
        var readModels = Substitute.For<IReadModels>();
        _eventStore.ReadModels.Returns(readModels);
        readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)_providerId).Returns(new ConfiguredAIProvider(_providerId, AIProviderType.OpenAI, "sk-fake-test-token")
        {
            AvailableModels = [new("gpt-5")]
        });
    }

    async Task Because() => _rows = (await AvailableAIModelDiscovery.DiscoverModelsFor(_providerId, _eventStore)).ToArray();

    [Fact] void should_mark_rows_as_listed() => _rows.ShouldEachConformTo(row => row.Usability == ModelUsability.Listed);
    [Fact] void should_mark_capabilities_as_inferred() => _rows.ShouldEachConformTo(row => row.CapabilitySource == ModelCapabilitySource.Inferred);
}

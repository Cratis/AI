// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;

namespace Cratis.AI.Providers.AvailableModels.for_AvailableAIModelDiscovery.when_discovering_models_for;

public class an_unreleased_credential_envelope : Specification
{
    readonly AIProviderId _providerId = AIProviderId.New();
    IEventStore _eventStore;
    AvailableAIModelDiscovery[] _rows;

    void Establish()
    {
        _eventStore = Substitute.For<IEventStore>();
        var readModels = Substitute.For<IReadModels>();
        _eventStore.ReadModels.Returns(readModels);
        readModels.GetInstanceById<ConfiguredAIProvider>((EventSourceId)_providerId).Returns(new ConfiguredAIProvider(_providerId, AIProviderType.Anthropic, "enc:fake-envelope")
        {
            AvailableModels = [new("claude-sonnet-4-5")]
        });
    }

    async Task Because() => _rows = (await AvailableAIModelDiscovery.DiscoverModelsFor(_providerId, _eventStore)).ToArray();

    [Fact] void should_still_return_the_rows_with_unknown_usability() => _rows.Single().Usability.ShouldEqual(ModelUsability.Unknown);
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;
using Cratis.Json;

namespace Cratis.AI.Providers.AvailableModels.for_AvailableAIModelDiscovery.when_discovering_models_for;

public class a_subscription_provider_listed_with_its_usage_key : Specification
{
    static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { Converters = { new ConceptAsJsonConverterFactory() } };
    readonly AIProviderId _providerId = AIProviderId.New();
    IEventStore _eventStore;
    AvailableAIModelDiscovery[] _rows;
    string _payload;
    JsonElement _wire;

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

    async Task Because()
    {
        _rows = (await AvailableAIModelDiscovery.DiscoverModelsFor(_providerId, _eventStore)).ToArray();
        _payload = JsonSerializer.Serialize(_rows, _options);
        _wire = JsonSerializer.Deserialize<JsonElement[]>(_payload, _options)![0];
    }

    [Fact] void should_not_claim_which_credential_listed_the_catalog() => _rows.ShouldEachConformTo(row => row.Usability == ModelUsability.Unknown);
    [Fact] void should_serialize_unknown_usability() => _wire.GetProperty("usability").GetInt32().ShouldEqual((int)ModelUsability.Unknown);
    [Fact] void should_serialize_the_inferred_capability_source() => _wire.GetProperty("capabilitySource").GetInt32().ShouldEqual((int)ModelCapabilitySource.Inferred);
    [Fact] void should_not_contain_either_credential_in_the_payload() => _payload.ShouldNotContain("fake-");
}

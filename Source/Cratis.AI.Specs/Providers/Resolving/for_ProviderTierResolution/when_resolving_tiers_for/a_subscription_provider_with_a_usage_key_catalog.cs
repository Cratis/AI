// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Chronicle;
using Cratis.Chronicle.ReadModels;
using Cratis.Json;

namespace Cratis.AI.Providers.Resolving.for_ProviderTierResolution.when_resolving_tiers_for;

public class a_subscription_provider_with_a_usage_key_catalog : Specification
{
    static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { Converters = { new ConceptAsJsonConverterFactory() } };
    readonly AIProviderId _providerId = AIProviderId.New();
    IEventStore _eventStore;
    ProviderTierResolution[] _rows;
    string _payload;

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

    async Task Because()
    {
        _rows = (await ProviderTierResolution.ResolveTiersFor(_providerId, _eventStore)).ToArray();
        _payload = JsonSerializer.Serialize(_rows, _options);
    }

    [Fact] void should_still_derive_from_the_catalog() => _rows.ShouldEachConformTo(row => row.Source == TierModelSource.Derived);
    [Fact] void should_say_the_model_may_not_be_usable_with_the_configured_credential() => _rows.ShouldEachConformTo(row => row.Reason.Contains("may not be usable with the configured credential"));
    [Fact] void should_serialize_the_reason_on_the_wire() => JsonSerializer.Deserialize<JsonElement[]>(_payload, _options)![0].GetProperty("reason").GetString().ShouldContain("may not be usable with the configured credential");
    [Fact] void should_not_expose_the_credentials_in_the_payload() => _payload.ShouldNotContain("fake-");
}

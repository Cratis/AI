// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Microsoft.Extensions.Configuration;

namespace Cratis.AI.Egress.for_CredentialSlotBindings;

public class when_authorizing_a_handoff : Specification
{
    const string Provider = "46f38157-9011-446b-9faa-e818fc618a73";
    const string OtherProvider = "46f38157-9011-446b-9faa-e818fc618a74";
    const string Origin = "https://vendor.example";
    const string OtherOrigin = "https://other.example";
    const string Tenant = "TenantA";
    const string Key = "Cratis:AI:Egress:";

    [Theory]
    [InlineData(Tenant, Provider, "OpenAI", "Completion", "ApiKey", Origin, true)]
    [InlineData(Tenant, Provider, "OpenAI", "Completion", "ApiKey", OtherOrigin, false)]
    [InlineData("TenantB", Provider, "OpenAI", "Completion", "ApiKey", Origin, false)]
    [InlineData(Tenant, OtherProvider, "OpenAI", "Completion", "ApiKey", Origin, false)]
    [InlineData(Tenant, Provider, "OpenAICompatible", "Completion", "ApiKey", Origin, false)]
    [InlineData(Tenant, Provider, "OpenAI", "Usage", "ApiKey", Origin, false)]
    [InlineData(Tenant, Provider, "OpenAI", "Exchange", "ApiKey", Origin, false)]
    [InlineData(Tenant, Provider, "OpenAI", "Completion", "Subscription", Origin, false)]
    public void should_match_all_trusted_parts_of_the_slot_and_origin(string tenant, string provider, string type, string purpose, string kind, string target, bool approved)
    {
        var slot = new CredentialSlot(tenant, provider, Enum.Parse<AIProviderType>(type), Enum.Parse<CredentialPurpose>(purpose), Enum.Parse<CredentialKind>(kind));

        Bindings("true").Allows(slot, new(target), hasCredential: true).ShouldEqual(approved);
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData("false", true, true)]
    [InlineData("true", false, true)]
    [InlineData("true", true, false)]
    public void should_require_a_trusted_slot_only_when_binding_is_on_and_a_credential_is_used(string? enabled, bool hasCredential, bool approved) =>
        Bindings(enabled).Allows(null, new(Origin), hasCredential).ShouldEqual(approved);

    [Fact]
    public void should_reject_an_origin_approved_only_for_the_internal_decision_engine() =>
        Assert.Throws<InvalidOperationException>(() => Bindings("true", "http://engine.example:8080"));

    static CredentialSlotBindings Bindings(string? enabled, string bindingOrigin = Origin)
    {
        const string binding = Key + "CredentialBindings:0:";
        var values = new Dictionary<string, string?>
        {
            [Key + "AllowedOrigins:0:Origin"] = Origin,
            [Key + "AllowedOrigins:1:Origin"] = OtherOrigin,
            [Key + "DecisionEngineOrigins:0:Origin"] = "http://engine.example:8080",
            [Key + "DecisionEngineOrigins:0:Destinations:0"] = "10.0.0.1",
            [binding + "Namespace"] = Tenant,
            [binding + "ProviderId"] = Provider,
            [binding + "Purpose"] = "Completion",
            [binding + "ProviderType"] = "OpenAI",
            [binding + "Origin"] = bindingOrigin
        };
        if (enabled is not null)
        {
            values.Add(Key + "RequireCredentialBinding", enabled);
        }

        var section = OutboundOptions.ReadSection(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        return new(section, new(section.GetSection("AllowedOrigins")));
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Providers;
using Microsoft.Extensions.Configuration;

namespace Cratis.AI.Egress.for_TenantEndpointPolicy;

public class when_checking_the_configured_origin : Specification
{
    const string PublicEndpoint = "https://models.invalid/v1";
    const string PinnedEndpoint = "http://localhost:11434";
    TenantEndpointPolicy _policy;

    void Establish()
    {
        var egress = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Egress:TenantEndpoints:Enabled"] = "true",
            ["Egress:TenantEndpoints:ProviderTypes:0"] = "OpenAICompatible",
            ["Egress:TenantEndpoints:PinnedOrigins:0:Origin"] = PinnedEndpoint,
            ["Egress:TenantEndpoints:PinnedOrigins:0:Destinations:0"] = "127.0.0.1",
            ["Egress:TenantEndpoints:PinnedOrigins:0:Namespaces:0"] = "org-a"
        }).Build().GetSection("Egress");
        _policy = new TenantEndpointPolicy(egress, new OutboundOptions(egress.GetSection("AllowedOrigins")));
    }

    [Theory]
    [InlineData(PublicEndpoint, PublicEndpoint + "/chat/completions", null)]
    [InlineData(PinnedEndpoint, PinnedEndpoint + "/v1/chat/completions", "127.0.0.1/32")]
    void should_approve_the_tenants_own_endpoint_with_the_expected_pins(string endpoint, string url, string? pin)
    {
        var target = new Uri(url);
        _policy.TryApprove(Provider(AIProviderType.OpenAICompatible, endpoint), target, "org-a", out var origin).ShouldBeTrue();
        _policy.Destinations.TryGetDestinations(target, out var destination, out var pins).ShouldBeTrue();
        destination.ShouldEqual(origin);
        if (pin is null)
        {
            pins.Length.ShouldEqual(0);
        }
        else
        {
            pins.Single().ShouldEqual(IPNetwork.Parse(pin));
        }
    }

    [Theory]
    [InlineData(AIProviderType.OpenAICompatible, PublicEndpoint, "https://other.invalid/v1", "org-a")]
    [InlineData(AIProviderType.OpenAI, PublicEndpoint, PublicEndpoint, "org-a")]
    [InlineData(AIProviderType.ZAI, PublicEndpoint, PublicEndpoint, "org-a")]
    [InlineData(AIProviderType.OpenAICompatible, "", PublicEndpoint, "org-a")]
    [InlineData(AIProviderType.OpenAICompatible, "https://u@models.invalid/v1", PublicEndpoint, "org-a")]
    [InlineData(AIProviderType.OpenAICompatible, "http://localhost:11435", "http://localhost:11435/v1", "org-a")]
    [InlineData(AIProviderType.OpenAICompatible, PinnedEndpoint, PinnedEndpoint, "org-b")]
    [InlineData(AIProviderType.OpenAICompatible, PinnedEndpoint, PinnedEndpoint, "ORG-A")]
    void should_refuse_an_endpoint_outside_the_providers_approval(AIProviderType type, string endpoint, string url, string ns) =>
        _policy.TryApprove(Provider(type, endpoint), new Uri(url), ns, out _).ShouldBeFalse();

    static ConfiguredAIProvider Provider(AIProviderType type, string endpoint) =>
        new(AIProviderId.New(), type, AIProviderApiKey.NotSet) { Endpoint = endpoint };
}

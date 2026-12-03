// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Configuration;

namespace Cratis.AI.Egress.for_TenantEndpointPolicy;

public class when_reading_invalid_tenant_endpoint_settings : Specification
{
    [Theory]
    [InlineData("Unexpected", "true")]
    [InlineData("ProviderTypes:0", "OpenAI")]
    [InlineData("ProviderTypes:0", "Anthropic")]
    [InlineData("ProviderTypes:0", "Copilot")]
    [InlineData("ProviderTypes:0", "OpenAICodex")]
    [InlineData("ProviderTypes:0", "DecisionEngine")]
    [InlineData("ProviderTypes:1", "openAICompatible")]
    [InlineData("PinnedOrigins:0:Destinations:0", null)]
    [InlineData("PinnedOrigins:0:Namespaces:0", null)]
    [InlineData("PinnedOrigins:0:Namespaces:0", " ")]
    [InlineData("PinnedOrigins:0:Namespaces:1", "org-a")]
    [InlineData("PinnedOrigins:0:Destinations:0", "10.0.0.0/8")]
    [InlineData("PinnedOrigins:0:Destinations:0", "169.254.169.254")]
    [InlineData("PinnedOrigins:0:Origin", "https://host-list.invalid")]
    void should_refuse_invalid_settings_even_when_disabled(string key, string? value)
    {
        var settings = new Dictionary<string, string?>
        {
            ["AllowedOrigins:0:Origin"] = "https://host-list.invalid",
            ["TenantEndpoints:Enabled"] = "false",
            ["TenantEndpoints:ProviderTypes:0"] = "OpenAICompatible",
            ["TenantEndpoints:PinnedOrigins:0:Origin"] = "http://models.invalid:11434",
            ["TenantEndpoints:PinnedOrigins:0:Destinations:0"] = "127.0.0.1",
            ["TenantEndpoints:PinnedOrigins:0:Namespaces:0"] = "org-a"
        };
        if (value is null)
        {
            settings.Remove($"TenantEndpoints:{key}");
        }
        else
        {
            settings[$"TenantEndpoints:{key}"] = value;
        }

        var egress = new ConfigurationBuilder().AddInMemoryCollection(settings.Select(setting =>
            new KeyValuePair<string, string?>($"Egress:{setting.Key}", setting.Value))).Build().GetSection("Egress");
        var exception = Catch.Exception(() => _ = new TenantEndpointPolicy(egress, new OutboundOptions(egress.GetSection("AllowedOrigins"))));

        exception.ShouldBeOfExactType<InvalidOperationException>();
    }
}

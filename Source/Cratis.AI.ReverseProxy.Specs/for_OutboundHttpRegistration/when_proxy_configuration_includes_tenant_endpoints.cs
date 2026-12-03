// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Egress;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.ReverseProxy.for_OutboundHttpRegistration;

public class when_proxy_configuration_includes_tenant_endpoints : Specification
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_accept_the_section_without_expanding_the_allowed_origins(bool discovery)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = "https://host-models.invalid",
            ["Cratis:AI:Egress:TenantEndpoints:Enabled"] = "true"
        }).Build();
        var registrations = new ServiceCollection();
        var key = discovery ? OutboundHttpRegistration.Discovery : OutboundHttpRegistration.Streaming;
        if (discovery)
        {
            registrations.AddGuardedCratisAIModelDiscovery(configuration);
        }
        else
        {
            registrations.AddGuardedCratisAIReverseProxy(configuration);
        }

        using var services = registrations.BuildServiceProvider();
        var isAllowed = services.GetRequiredKeyedService<Func<Uri, bool>>(key);
        isAllowed(new("https://host-models.invalid/v1")).ShouldBeTrue();
        isAllowed(new("https://tenant-models.invalid/v1")).ShouldBeFalse();
    }
}

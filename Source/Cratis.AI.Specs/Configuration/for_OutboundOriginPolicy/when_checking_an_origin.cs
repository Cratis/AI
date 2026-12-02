// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Egress;
using Cratis.AI.ReverseProxy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Configuration.for_OutboundOriginPolicy;

public class when_checking_an_origin : Specification
{
    const string AllowedOrigin = "https://models.test";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void should_allow_a_canonical_origin_regardless_of_package_registration_order(bool discoveryFirst)
    {
        var services = WithAllowedOrigin();
        if (discoveryFirst)
        {
            services.AddCratisAIModelDiscovery();
        }

        services.AddCratisAI(_ => { });
        if (!discoveryFirst)
        {
            services.AddCratisAIModelDiscovery();
        }

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<OutboundOriginPolicy>().IsAllowed(new Uri("https://MODELS.test:443/v1/messages?stream=true")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("https://other.test/v1/messages")]
    [InlineData("https://models.test:8443/v1/messages")]
    [InlineData("http://models.test/v1/messages")]
    [InlineData("https://user@models.test/v1/messages")]
    [InlineData("https://models.test/v1/messages#fragment")]
    [InlineData("/v1/messages")]
    [InlineData(null)]
    public void should_deny_an_unlisted_origin_or_malformed_endpoint(string? endpoint)
    {
        using var provider = WithAllowedOrigin().AddCratisAI(_ => { }).BuildServiceProvider();
        var uri = endpoint is null ? null : new Uri(endpoint, UriKind.RelativeOrAbsolute);
        provider.GetRequiredService<OutboundOriginPolicy>().IsAllowed(uri).ShouldBeFalse();
    }

    [Fact]
    public void should_deny_an_origin_when_no_policy_is_configured()
    {
        using var provider = new ServiceCollection().AddCratisAI(_ => { }).BuildServiceProvider();
        provider.GetRequiredService<OutboundOriginPolicy>().IsAllowed(new Uri(AllowedOrigin)).ShouldBeFalse();
    }

    static IServiceCollection WithAllowedOrigin() => new ServiceCollection().AddSingleton<IConfiguration>(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cratis:AI:Egress:AllowedOrigins:0:Origin"] = AllowedOrigin
        }).Build());
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.for_OutboundHttpRegistration.given;

namespace Cratis.AI.ReverseProxy.for_OutboundHttpRegistration;

public class when_a_pinned_tenant_origin_resolves_elsewhere : an_outbound_host
{
    [Theory]
    [InlineData("127.0.0.2", 0)]
    [InlineData("93.184.216.34", 0)]
    [InlineData("127.0.0.1", 1)]
    async Task should_connect_only_to_the_pin(string answer, int expectedConnections)
    {
        var address = IPAddress.Parse(answer);
        using var client = new HttpClient(TenantHandler(_ => Task.FromResult<IPAddress[]>([address]), pin: "127.0.0.1"));
        using var request = TenantRequest();

        var failure = await Catch.Exception(() => client.SendAsync(request, TestContext.Current.CancellationToken));

        failure.ShouldBeOfExactType<HttpRequestException>();
        Resolved.Count.ShouldEqual(1);
        Connected.Count.ShouldEqual(expectedConnections);
        Connected.All(endpoint => endpoint.Address.Equals(IPAddress.Loopback)).ShouldBeTrue();
    }
}

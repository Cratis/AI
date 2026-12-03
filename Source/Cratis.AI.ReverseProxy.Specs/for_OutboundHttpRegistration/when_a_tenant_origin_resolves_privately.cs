// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.for_OutboundHttpRegistration.given;

namespace Cratis.AI.ReverseProxy.for_OutboundHttpRegistration;

public class when_a_tenant_origin_resolves_privately : an_outbound_host
{
    [Theory]
    [InlineData("10.0.0.5", false)]
    [InlineData("10.0.0.5", true)]
    [InlineData("127.0.0.1", false)]
    async Task should_refuse_the_whole_answer(string privateAddress, bool mixed)
    {
        var address = IPAddress.Parse(privateAddress);
        using var client = new HttpClient(TenantHandler(_ => Task.FromResult<IPAddress[]>(mixed ? [PublicAddress, address] : [address])));
        using var request = TenantRequest();

        var failure = await Catch.Exception(() => client.SendAsync(request, TestContext.Current.CancellationToken));

        failure.ShouldBeOfExactType<HttpRequestException>();
        Resolved.Count.ShouldEqual(1);
        Connected.Count.ShouldEqual(0);
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.for_OutboundHttpRegistration.given;

namespace Cratis.AI.ReverseProxy.for_OutboundHttpRegistration;

public class when_connecting_to_an_unlisted_tenant_origin : an_outbound_host
{
    [Fact]
    async Task should_connect_to_the_resolved_public_address()
    {
        using var client = new HttpClient(TenantHandler(_ => Task.FromResult<IPAddress[]>([PublicAddress])));
        using var request = TenantRequest();

        var failure = await Catch.Exception(() => client.SendAsync(request, TestContext.Current.CancellationToken));

        failure.ShouldBeOfExactType<HttpRequestException>();
        Connected.ShouldEqual(new[] { new IPEndPoint(PublicAddress, 443) });
    }
}

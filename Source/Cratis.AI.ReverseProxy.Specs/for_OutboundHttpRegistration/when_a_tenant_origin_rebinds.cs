// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.for_OutboundHttpRegistration.given;

namespace Cratis.AI.ReverseProxy.for_OutboundHttpRegistration;

public class when_a_tenant_origin_rebinds : an_outbound_host
{
    [Fact]
    async Task should_check_the_address_again_before_opening_another_connection()
    {
        var address = PublicAddress;
        await Send();
        address = IPAddress.Parse("10.0.0.5");
        await Send();

        Resolved.Count.ShouldEqual(2);
        Connected.ShouldEqual(new[] { new IPEndPoint(PublicAddress, 443) });

        async Task Send()
        {
            using var client = new HttpClient(TenantHandler(_ => Task.FromResult<IPAddress[]>([address])));
            using var request = TenantRequest();
            (await Catch.Exception(() => client.SendAsync(request, TestContext.Current.CancellationToken))).ShouldBeOfExactType<HttpRequestException>();
        }
    }
}

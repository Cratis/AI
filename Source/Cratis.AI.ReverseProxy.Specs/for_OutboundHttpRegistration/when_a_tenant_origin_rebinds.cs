// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.for_OutboundHttpRegistration.given;

namespace Cratis.AI.ReverseProxy.for_OutboundHttpRegistration;

public class when_a_tenant_origin_rebinds : an_outbound_host
{
    Exception? _secondFailure;
    IPEndPoint[] _firstConnections = [];

    async Task Because()
    {
        var address = PublicAddress;
        using var client = new HttpClient(TenantHandler(_ => Task.FromResult<IPAddress[]>([address])));

        // The fake connector records the first dial and throws, leaving no live connection in this pool.
        await Send(client);
        _firstConnections = Connected.ToArray();
        address = IPAddress.Parse("10.0.0.5");
        _secondFailure = await Send(client);
    }

    [Fact] void should_dial_the_public_answer_first() => _firstConnections.Single().ShouldEqual(new IPEndPoint(PublicAddress, 443));
    [Fact] void should_resolve_again_in_the_same_pool() => Resolved.Count.ShouldEqual(2);
    [Fact] void should_refuse_the_second_request() => _secondFailure.ShouldBeOfExactType<HttpRequestException>();
    [Fact] void should_not_dial_the_rebound_address() => Connected.Count.ShouldEqual(1);

    static async Task<Exception?> Send(HttpClient client)
    {
        using var request = TenantRequest();
        return await Catch.Exception(async () =>
        {
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        });
    }
}

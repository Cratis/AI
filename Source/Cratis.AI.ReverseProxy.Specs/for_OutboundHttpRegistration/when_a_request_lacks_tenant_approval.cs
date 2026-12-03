// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.for_OutboundHttpRegistration.given;

namespace Cratis.AI.ReverseProxy.for_OutboundHttpRegistration;

public class when_a_request_lacks_tenant_approval : an_outbound_host
{
    [Theory]
    [InlineData(null)]
    [InlineData("other-models.invalid")]
    async Task should_refuse_the_request_before_resolving_the_target(string? approvedHost)
    {
        using var client = new HttpClient(TenantHandler(_ => Task.FromResult<IPAddress[]>([PublicAddress])));
        using var request = TenantRequest(approvedHost);

        var failure = await Catch.Exception(() => client.SendAsync(request, TestContext.Current.CancellationToken));

        failure.ShouldBeOfExactType<HttpRequestException>();
        Resolved.Count.ShouldEqual(0);
        Connected.Count.ShouldEqual(0);
    }
}

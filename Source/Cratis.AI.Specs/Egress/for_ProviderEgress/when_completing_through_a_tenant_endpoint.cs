// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Egress.for_ProviderEgress.given;
using Microsoft.Extensions.AI;

namespace Cratis.AI.Egress.for_ProviderEgress;

public class when_completing_through_a_tenant_endpoint : a_guarded_provider
{
    ChatResponse _response;

    void Establish() => Store(Provider);

    async Task Because() => _response = await Complete(() => new(HttpStatusCode.OK)
    {
        Content = Json("""{"id":"fixture","object":"chat.completion","created":0,"model":"fixture","choices":[{"index":0,"message":{"role":"assistant","content":"ready"},"finish_reason":"stop"}]}""")
    });

    [Fact] void should_return_the_completion() => _response.Text.ShouldEqual("ready");
    [Fact] void should_send_one_request() => TenantHits.ShouldEqual(1);
    [Fact] void should_use_the_configured_endpoint() => SeenUri.ShouldEqual(Target);
    [Fact] void should_mark_the_request_approved() => SawApproval.ShouldBeTrue();
}

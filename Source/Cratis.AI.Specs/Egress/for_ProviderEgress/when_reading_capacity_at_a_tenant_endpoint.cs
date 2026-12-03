// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Egress.for_ProviderEgress.given;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Capacity;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Egress.for_ProviderEgress;

public class when_reading_capacity_at_a_tenant_endpoint : a_guarded_provider
{
    ConfiguredAIProvider _zai;
    int _windows;

    void Establish()
    {
        _zai = Provider with { Type = AIProviderType.ZAI };
        Store(_zai);
    }

    async Task Because()
    {
        await using var services = Services(respond: _ => new(HttpStatusCode.OK)
        {
            Content = Json("""{"data":{"limits":[{"type":"TOKENS_LIMIT","unit":3,"number":1,"percentage":20}]}}""")
        });
        var report = await services.GetRequiredService<ZAICodingPlanCapacity>().Report(_zai, TestContext.Current.CancellationToken);
        _windows = report.Windows.Count;
    }

    [Fact] void should_return_the_capacity_window() => _windows.ShouldEqual(1);
    [Fact] void should_use_the_configured_origin() => SeenUri!.GetLeftPart(UriPartial.Authority).ShouldEqual(Origin);
    [Fact] void should_send_one_request() => TenantHits.ShouldEqual(1);
    [Fact] void should_mark_the_request_approved() => SawApproval.ShouldBeTrue();
}

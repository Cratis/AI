// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Egress.for_ProviderEgress.given;
using Cratis.AI.Providers;
using Cratis.Arc.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Egress.for_ProviderEgress;

public class when_the_current_provider_cannot_approve_the_request : a_guarded_provider
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_refuse_an_unresolved_tenant(bool registerTenant)
    {
        Tenant.Current.Returns((TenantId)" ");
        Store(Provider);
        await using var services = Services(registerTenant: registerTenant);

        (await Send(services)).ShouldBeOfExactType<HttpRequestException>();
        TenantHits.ShouldEqual(0);
    }

    [Theory]
    [InlineData("not in namespace")]
    [InlineData("different endpoint")]
    [InlineData("different type")]
    [InlineData("different tenant")]
    async Task should_refuse_a_client_without_a_current_matching_provider(string change)
    {
        if (change != "not in namespace")
        {
            Store(change switch
            {
                "different endpoint" => Provider with { Endpoint = "https://other.invalid/v1" },
                "different type" => Provider with { Type = AIProviderType.AzureOpenAI },
                _ => Provider
            });
        }

        await using var services = Services();
        Action? switchTenant = change == "different tenant" ? () => Tenant.Current.Returns((TenantId)"org-b") : null;

        (await Send(services, beforeSend: switchTenant)).ShouldBeOfExactType<HttpRequestException>();
        TenantHits.ShouldEqual(0);
    }

    [Fact]
    async Task should_refuse_a_follow_up_send_to_a_different_origin_on_the_same_client()
    {
        Store(Provider);
        await using var services = Services(respond: _ => new(HttpStatusCode.Redirect) { Headers = { Location = new("https://other.invalid") } });
        using var client = services.GetRequiredService<ProviderEgress>().CreateClient(Provider, Target, null, hasCredential: false);

        using var first = await client.GetAsync(Target, TestContext.Current.CancellationToken);
        var exception = await Catch.Exception(() => client.GetAsync(first.Headers.Location, TestContext.Current.CancellationToken));

        first.StatusCode.ShouldEqual(HttpStatusCode.Redirect);
        exception.ShouldBeOfExactType<HttpRequestException>();
        TenantHits.ShouldEqual(1);
    }
}

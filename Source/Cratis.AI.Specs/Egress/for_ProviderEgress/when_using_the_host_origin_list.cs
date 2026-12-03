// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Egress.for_ProviderEgress.given;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Egress.for_ProviderEgress;

public class when_using_the_host_origin_list : a_guarded_provider
{
    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    async Task should_keep_the_existing_refusal_and_not_register_a_tenant_handler(bool? enabled)
    {
        Store(Provider);
        await using var services = Services(enabled: enabled);

        var failure = await Send(services);

        failure.ShouldBeOfExactType<HttpRequestException>();
        failure!.Message.ShouldEqual("The provider request is not allowed by AI egress policy.");
        services.GetKeyedService<HttpMessageHandler>(OutboundHttpRegistration.TenantProviders).ShouldBeNull();
        HostHits.ShouldEqual(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    async Task should_send_through_the_host_handler_for_a_host_list_origin(bool? enabled)
    {
        await using var services = Services(enabled: enabled, allowedByHost: true);

        (await Send(services)).ShouldBeNull();
        HostHits.ShouldEqual(1);
        TenantHits.ShouldEqual(0);
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Egress.for_ProviderEgress.given;

namespace Cratis.AI.Egress.for_ProviderEgress;

public class when_binding_is_required_for_a_tenant_endpoint : a_guarded_provider
{
    [Theory]
    [InlineData(true, "correct", true)]
    [InlineData(true, "other-provider", false)]
    [InlineData(true, null, false)]
    [InlineData(false, null, true)]
    async Task should_send_only_with_the_required_binding(bool credentialed, string? slot, bool approved)
    {
        Store(Provider);
        await using var services = Services(bind: true);

        var failure = await Send(services, credentialed, slot);

        if (approved)
        {
            failure.ShouldBeNull();
        }
        else
        {
            failure.ShouldBeOfExactType<HttpRequestException>();
        }

        TenantHits.ShouldEqual(approved ? 1 : 0);
    }
}

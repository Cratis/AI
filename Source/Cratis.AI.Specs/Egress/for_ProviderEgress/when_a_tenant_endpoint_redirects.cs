// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.Egress.for_ProviderEgress.given;

namespace Cratis.AI.Egress.for_ProviderEgress;

public class when_a_tenant_endpoint_redirects : a_guarded_provider
{
    Exception? _failure;

    void Establish() => Store(Provider);

    async Task Because() => _failure = await Catch.Exception(() => Complete(() => new(HttpStatusCode.Redirect)
    {
        Headers = { Location = new("http://169.254.169.254/") }
    }));

    [Fact] void should_report_a_failure_to_the_caller() => _failure.ShouldNotBeNull();
    [Fact] void should_not_follow_the_redirect() => TenantHits.ShouldEqual(1);
    [Fact] void should_only_reach_the_approved_endpoint() => SeenUri.ShouldEqual(Target);
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Microsoft.Extensions.Configuration;

namespace Cratis.AI.Egress.for_TenantEndpointPolicy;

public class when_tenant_endpoints_are_absent : Specification
{
    TenantEndpointPolicy _policy;
    bool _approved;

    void Establish()
    {
        var egress = new ConfigurationBuilder().Build().GetSection("Egress");
        _policy = new TenantEndpointPolicy(egress, new OutboundOptions(egress.GetSection("AllowedOrigins")));
    }

    void Because()
    {
        const string endpoint = "https://models.invalid/v1";
        var provider = new ConfiguredAIProvider(AIProviderId.New(), AIProviderType.OpenAICompatible, AIProviderApiKey.NotSet) { Endpoint = endpoint };
        _approved = _policy.TryApprove(provider, new Uri(endpoint), "org-a", out _);
    }

    [Fact] void should_disable_tenant_endpoints() => _policy.Enabled.ShouldBeFalse();
    [Fact] void should_not_approve_a_tenant_origin() => _approved.ShouldBeFalse();
}

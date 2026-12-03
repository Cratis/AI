// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.AI.Providers.Capacity;
using Cratis.AI.Providers.UsageReporting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Egress;

/// <summary>Preserves provider identity through the usage and capacity send paths.</summary>
internal static class GuardedUsageRegistration
{
    /// <summary>Registers checked replacements for type-discovered usage and capacity reporters.</summary>
    /// <param name="services">The host's service registrations.</param>
    internal static void Apply(IServiceCollection services)
    {
        services.AddTransient(provider => new AnthropicUsageReporting(HttpFactory(provider), provider.GetRequiredService<TimeProvider>()) { Egress = Egress(provider) });
        services.AddTransient(provider => new OpenAIUsageReporting(HttpFactory(provider), provider.GetRequiredService<TimeProvider>()) { Egress = Egress(provider) });
        services.AddTransient(provider => new ChatGPTSubscriptionCapacity(HttpFactory(provider), provider.GetRequiredService<TimeProvider>(), Options(provider)) { Egress = Egress(provider) });
        services.AddTransient(provider => new ClaudeSubscriptionCapacity(HttpFactory(provider), Options(provider)) { Egress = Egress(provider) });
        services.AddTransient(provider => new CopilotCapacity(HttpFactory(provider), Options(provider)) { Egress = Egress(provider) });
        services.AddTransient(provider => new ZAICodingPlanCapacity(HttpFactory(provider), Options(provider)) { Egress = Egress(provider) });
    }

    static IHttpClientFactory HttpFactory(IServiceProvider provider) => provider.GetRequiredService<IHttpClientFactory>();

    static ProviderEgress Egress(IServiceProvider provider) => provider.GetRequiredService<ProviderEgress>();

    static IOptions<AIProviderOptions> Options(IServiceProvider provider) => provider.GetRequiredService<IOptions<AIProviderOptions>>();
}

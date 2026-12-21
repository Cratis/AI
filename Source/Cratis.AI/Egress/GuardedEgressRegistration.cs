// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using Cratis.AI.Conversations;
using Cratis.AI.Decisions;
using Cratis.AI.Decisions.BuiltIn;
using Cratis.AI.Decisions.Jev;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.AvailableModels;
using Cratis.AI.Providers.AzureOpenAI;
using Cratis.AI.Providers.Copilot;
using Cratis.AI.Providers.OpenAI;
using Cratis.AI.Providers.OpenAICompatible;
using Cratis.AI.Providers.Pools;
using Cratis.AI.Providers.ZAI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Egress;

/// <summary>Captures host egress policy before applying guarded DI registrations.</summary>
internal sealed class GuardedEgressRegistration
{
    const string Registration = "Cratis.AI.Egress.Registration";
    readonly OutboundOptions _providers;
    readonly OutboundOptions _engines;
    readonly CredentialSlotBindings _bindings;
    readonly TenantEndpointPolicy _tenants;
    readonly bool _isolatedSubprocesses;
    readonly FrozenSet<AIProviderType> _unguardedSubprocessProviders;

    /// <summary>Validates configuration and takes immutable snapshots of the two authorities.</summary>
    /// <param name="configuration">The host's configuration.</param>
    internal GuardedEgressRegistration(IConfiguration configuration)
    {
        var section = OutboundOptions.ReadSection(configuration);
        _providers = new(section.GetSection("AllowedOrigins"));
        _engines = new(section.GetSection("DecisionEngineOrigins"));
        _bindings = new(section, _providers);
        _tenants = new(section, _providers);
        _isolatedSubprocesses = OutboundOptions.Switch(section, "AllowNetworkIsolatedSubprocesses");
        _unguardedSubprocessProviders = OutboundOptions.List(section.GetSection("UnguardedSubprocessProviders"))
            .Select(ReadSubprocessProvider).ToFrozenSet();
    }

    /// <summary>Returns the canonical policy identity.</summary>
    /// <returns>The registration identity.</returns>
    internal string Identity() => $"{_providers.Identity()}\n\n{_engines.Identity()}\n\n{_bindings.Identity()}\n\n{_isolatedSubprocesses}\n\n" +
        $"{string.Join(',', _unguardedSubprocessProviders.Order())}\n\n{_tenants.Identity()}";

    /// <summary>Installs guarded services once the builder callback is complete.</summary>
    /// <param name="services">The host's service registrations.</param>
    internal void Apply(IServiceCollection services)
    {
        if (!OutboundHttpRegistration.RegisterSnapshot(services, Registration, Identity()))
        {
            return;
        }

        OutboundHttpRegistration.Add(services, OutboundHttpRegistration.Providers, _providers);
        OutboundHttpRegistration.Add(services, OutboundHttpRegistration.Engines, _engines);
        if (_tenants.Enabled)
        {
            OutboundHttpRegistration.Add(services, OutboundHttpRegistration.TenantProviders, _tenants.Destinations);
        }

        services.AddSingleton(new OutboundOriginPolicy(_providers));
        services.AddSingleton(provider => new ProviderEgress(
            provider, _bindings, _providers, _isolatedSubprocesses, _unguardedSubprocessProviders, _tenants.Enabled ? _tenants : null));
        if (_unguardedSubprocessProviders.Count > 0)
        {
            services.AddHostedService(provider => new SubprocessEgressWarnings(
                _unguardedSubprocessProviders, provider.GetRequiredService<ILogger<SubprocessEgressWarnings>>()));
        }

        RegisterDecisions(services);
        RegisterCompletions(services);
        GuardedUsageRegistration.Apply(services);
        RegisterExchanges(services);
        services.Replace(ServiceDescriptor.Singleton<IModelCatalogReader>(provider => new ModelCatalogReader(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<ILogger<ModelCatalogReader>>()) { Egress = provider.GetRequiredService<ProviderEgress>() }));
        services.Replace(ServiceDescriptor.Transient<IProviderChatClientFactory, GuardedChatClients>());
    }

    static AIProviderType ReadSubprocessProvider(IConfigurationSection entry) =>
        !entry.GetChildren().Any() && string.Equals(entry.Value, nameof(AIProviderType.Anthropic), StringComparison.OrdinalIgnoreCase)
            ? AIProviderType.Anthropic
            : throw OutboundOptions.Invalid();

    static void RegisterCompletions(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<IClaudeCodeCompletion>(provider => new ClaudeCodeCompletion(
            provider.GetRequiredService<IClaudeCodeProcess>()) { Egress = provider.GetRequiredService<ProviderEgress>() }));
        services.AddTransient(provider => new AnthropicProviderClient(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<IAIProviderQuotaTracker>(),
            provider.GetRequiredService<IClaudeCodeCompletion>(),
            provider.GetRequiredService<ILogger<AnthropicProviderClient>>()) { Egress = provider.GetRequiredService<ProviderEgress>() });
        services.AddTransient(provider => new OpenAIProviderClient(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<IAIProviderQuotaTracker>(),
            provider.GetRequiredService<ILogger<OpenAIProviderClient>>()) { Egress = provider.GetRequiredService<ProviderEgress>() });
        services.AddTransient(provider => new AzureOpenAIProviderClient(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<IAIProviderQuotaTracker>(),
            provider.GetRequiredService<ILogger<AzureOpenAIProviderClient>>()) { Egress = provider.GetRequiredService<ProviderEgress>() });
        services.AddTransient(provider => new OpenAICompatibleProviderClient(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<IAIProviderQuotaTracker>(),
            provider.GetRequiredService<ILogger<OpenAICompatibleProviderClient>>()) { Egress = provider.GetRequiredService<ProviderEgress>() });
        services.AddTransient(provider => new ZAIProviderClient(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<IAIProviderQuotaTracker>(),
            provider.GetRequiredService<ILogger<ZAIProviderClient>>()) { Egress = provider.GetRequiredService<ProviderEgress>() });
    }

    static void RegisterExchanges(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<IOpenAISubscriptionTokens>(provider => new OpenAISubscriptionTokens(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<ILogger<OpenAISubscriptionTokens>>()) { Egress = provider.GetRequiredService<ProviderEgress>() }));
        services.Replace(ServiceDescriptor.Singleton<IClaudeSubscriptionTokens>(provider => new ClaudeSubscriptionTokens(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<ILogger<ClaudeSubscriptionTokens>>()) { Egress = provider.GetRequiredService<ProviderEgress>() }));
        services.Replace(ServiceDescriptor.Singleton<ICopilotApiTokens>(provider => new CopilotApiTokens(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<ILogger<CopilotApiTokens>>()) { Egress = provider.GetRequiredService<ProviderEgress>() }));
        services.Replace(ServiceDescriptor.Singleton<ICopilotDeviceTokens>(provider => new CopilotDeviceTokens(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<IOptions<CopilotOptions>>(),
            provider.GetRequiredService<ILogger<CopilotDeviceTokens>>()) { Egress = provider.GetRequiredService<ProviderEgress>() }));
    }

    static void RegisterDecisions(IServiceCollection services)
    {
        if (!services.Any(service => service.ServiceType == typeof(IDecisions)))
        {
            return;
        }

        services.Replace(ServiceDescriptor.Transient<BuiltInDecisionEngineClient>(provider =>
            new(provider.GetRequiredService<IHttpClientFactory>(), provider.GetRequiredService<ILogger<BuiltInDecisionEngineClient>>())
            {
                CheckedEngineClient = () => OutboundHttpRegistration.CreateClient(provider, OutboundHttpRegistration.Engines)
            }));

        // Decisions and health use IInstancesOf<T>, which resolves each discovered concrete type.
        services.Replace(ServiceDescriptor.Transient<JevDecisionEngineClient>(provider =>
        {
            var egress = provider.GetRequiredService<ProviderEgress>();
            return new JevDecisionEngineClient(provider.GetRequiredService<IHttpClientFactory>(), provider.GetRequiredService<ILogger<JevDecisionEngineClient>>())
            {
                CheckedEngineClient = target => egress.CreateClient(
                    target,
                    egress.SlotFor(DecisionEngineId.Default.Value, AIProviderType.DecisionEngine, CredentialPurpose.Completion, CredentialKind.ApiKey),
                    hasCredential: true)
            };
        }));
        var jev = services.Single(service => !service.IsKeyedService && service.ServiceType == typeof(IDecisionEngineClient) && service.ImplementationType == typeof(JevDecisionEngineClient));
        services[services.IndexOf(jev)] = ServiceDescriptor.Transient<IDecisionEngineClient>(provider => provider.GetRequiredService<JevDecisionEngineClient>());
    }
}

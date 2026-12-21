// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Abstractions;
using Cratis.AI.Agents;
using Cratis.AI.Conversations;
using Cratis.AI.Images;
using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.AvailableModels;
using Cratis.AI.Providers.OpenAI;
using Cratis.AI.Providers.Pools;
using Cratis.AI.Providers.Refreshing;
using Cratis.Arc.Authorization;
using Cratis.Arc.Tenancy;
using Cratis.Chronicle;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Configuration;

/// <summary>
/// Registers <c>Cratis.AI</c> into an <see cref="IServiceCollection"/>.
/// </summary>
public static class CratisAIServiceCollectionExtensions
{
    /// <summary>
    /// Adds <c>Cratis.AI</c>.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/> to add to.</param>
    /// <param name="configure">Callback for supplying the seams the package lets a host replace or opt into, such as <c>WithAgents</c> or <c>SeedOpenAIProvider</c>.</param>
    /// <returns>The <see cref="IServiceCollection"/> for continuation.</returns>
    /// <remarks>
    /// <para>
    /// <b>Must be called before <c>AddCratisArc()</c> and <c>AddChronicle()</c>.</b> Arc's type discovery
    /// snapshots the type universe the first time <c>Types.Instance</c> is touched, from whichever
    /// assemblies had already run their module initializers by that point - a lazily-loaded
    /// <c>Cratis.AI.dll</c> loaded afterwards contributes nothing, silently (plan Section 12.2 step 3).
    /// Calling this first forces the CLR to load the assembly - which runs its module initializer,
    /// which registers its type-discovery provider - before anything else can take that snapshot.
    /// </para>
    /// <code>
    /// builder.Services.AddCratisAI(ai => ai
    ///     .WithAgents&lt;OrganizationAgents&gt;());
    /// builder.AddCratisArc();
    /// builder.AddChronicle();
    /// </code>
    /// </remarks>
    /// <exception cref="CratisAIOrderingViolation">
    /// Thrown when the sentinel type cannot be found in the type universe immediately after
    /// registration - see <see cref="CratisAISentinel"/>. A hard startup failure here beats a
    /// projection or event type that silently never runs.
    /// </exception>
    public static IServiceCollection AddCratisAI(this IServiceCollection services, Action<CratisAIBuilder> configure)
    {
        var builder = new CratisAIBuilder(services);

        // No-op defaults for the optional seams, registered first so an explicit WithAlerts/
        // WithUsageAttribution call in `configure` overrides them (TryAdd* below keeps the earliest
        // registration when nothing does).
        services.AddSingleton<IAIAlerts, NoOpAIAlerts>();
        services.AddSingleton<IDefaultAgentInvocationModes, DefaultAgentInvocationModes>();
        services.AddSingleton<IAIUsageAttribution, NoAttributionAIUsageAttribution>();
        services.TryAddSingleton<IWorkInitiation, WorkInitiation>();
        services.TryAddTransient<IAIAdministrators, DenyAIAdministrators>();
        var managementPolicy = new AuthorizationPolicyRegistration(AIManagementPolicy.Name, typeof(AIManagementAuthorization));
        if (!services.Any(service => managementPolicy.Equals(service.ImplementationInstance)))
        {
            services.AddArcAuthorizationPolicy<AIManagementAuthorization>(AIManagementPolicy.Name);
        }
        services.TryAddTransient<IProviderSelectionAuthority, DenyProviderSelectionAuthority>();
        services.TryAddTransient<IProviderMemberAccess, ProviderMemberAccess>();

        configure(builder);
        builder.GuardedEgress?.Apply(services);

        // Reflection-based conventions skip the factory when the guarded implementation also exists.
        services.TryAddTransient<IProviderChatClientFactory, ProviderChatClientFactory>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddTransient<IImageModel>(provider => ActivatorUtilities.CreateInstance<ManagedImageModel>(
            provider,
            ActivatorUtilities.CreateInstance<ProviderAwareImageModel>(provider)));

        // Defaults for what a first host would otherwise have to write. Registered after `configure`
        // with TryAdd so anything the host supplied - WithAgents, or an identity provider of its own - wins.
        // TryAdd only yields to a registration made BEFORE this call; a host that registers its own
        // IIdentityProvider afterwards with a plain Add also wins, as the last registration.
        services.TryAddSingleton<IAIAgents, PurposeAgents>();
        services.AddHttpContextAccessor();

        services.AddHttpClient(VendorHttpClient.Name)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

        // A configured catalog address can carry an access token in its path, which the factory's
        // request logging would otherwise write at Information level.
        services.AddHttpClient(ModelCatalogReader.HttpClientName).RemoveAllLoggers();
        services.AddHttpClient(ModelCatalogReader.NoRedirectHttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.TryAddSingleton<Cratis.Chronicle.Identities.IIdentityProvider, Cratis.Chronicle.AspNetCore.Identities.IdentityProvider>();

        // Resolve the agent lookup in the caller's scope so tenant-scoped sources are not captured.
        services.AddTransient<IAgentExecution, AgentExecution>();

        // Process-local by design - see AIProviderQuotaTracker's own remarks. Registered here rather
        // than left for each IAIProviderClient to construct its own: every client and
        // AIProviderPoolDispatcher need to agree on the same instance for a report from one call to
        // be visible to the next (Cratis/AI#337).
        services.AddSingleton<IAIProviderQuotaTracker, AIProviderQuotaTracker>();
        services.AddTransient<IAIProviderPoolDispatcher, AIProviderPoolDispatcher>();
        services.TryAddSingleton(provider => new SubscriptionRotation(
            provider.GetRequiredService<IChronicleClient>(),
            provider.GetRequiredService<IOptions<ChronicleClientOptions>>(),
            provider.GetRequiredService<ITenantIdAccessor>()));
        services.TryAddSingleton<ISubscriptionCredentials>(provider => new SubscriptionCredentials(
            provider.GetRequiredService<SubscriptionRotation>(),
            provider.GetRequiredService<IOpenAISubscriptionTokens>(),
            provider.GetRequiredService<IClaudeSubscriptionTokens>(),
            provider.GetRequiredService<IAIAlerts>(),
            provider.GetRequiredService<IOptions<AIProviderOptions>>(),
            provider.GetRequiredService<ILogger<SubscriptionCredentials>>()));

        AssertLoadedIntoTypeUniverse();

        return services;
    }

    /// <summary>
    /// Forces the assembly to load without registering anything - for a consumer that wants the
    /// ordering guarantee without adopting the rest of the package yet. See <see cref="AddCratisAI"/>.
    /// </summary>
    public static void EnsureLoaded() => AssertLoadedIntoTypeUniverse();

    static void AssertLoadedIntoTypeUniverse()
    {
        if (!Cratis.Types.Types.Instance.All.Contains(typeof(CratisAISentinel)))
        {
            throw new CratisAIOrderingViolation();
        }
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers;
using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.OpenAI;
using Cratis.Arc.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Egress;

/// <summary>Checks provider origins and credential handoffs without transferring them to the engine authority.</summary>
/// <param name="services">The provider that owns the guarded sockets handler.</param>
/// <param name="bindings">The host-owned binding snapshot.</param>
/// <param name="origins">The approved provider origins.</param>
/// <param name="allowsSubprocesses">Whether the host independently isolates child network access.</param>
/// <param name="unguardedSubprocessProviders">Providers exempt from the isolation requirement.</param>
/// <param name="tenants">The opt-in tenant endpoint policy.</param>
internal sealed class ProviderEgress(
    IServiceProvider services,
    CredentialSlotBindings bindings,
    OutboundOptions origins,
    bool allowsSubprocesses,
    IReadOnlySet<AIProviderType> unguardedSubprocessProviders,
    TenantEndpointPolicy? tenants)
{
    /// <summary>Gets whether sends carrying a provider credential require a slot.</summary>
    internal bool RequiresBinding => bindings.Required;

    /// <summary>Checks a host-approved provider origin without resolving DNS.</summary>
    /// <param name="target">The actual destination.</param>
    /// <returns>Whether the origin is approved by the host.</returns>
    internal bool IsOriginAllowed(Uri target) => origins.IsAllowed(target);

    /// <summary>Describes the credential kind and slot used by a provider in the current tenant scope.</summary>
    /// <param name="provider">The configured provider.</param>
    /// <param name="purpose">The operation that receives the credential.</param>
    /// <returns>The trusted slot, if this caller has a tenant context.</returns>
    internal CredentialSlot? SlotFor(ConfiguredAIProvider provider, CredentialPurpose purpose)
    {
        if (!bindings.Required)
        {
            return null;
        }

        var kind = provider.Type switch
        {
            AIProviderType.OpenAI when OpenAICredential.IsSubscriptionCredential(provider.ApiKey) => CredentialKind.Subscription,
            AIProviderType.OpenAICodex or AIProviderType.Copilot => CredentialKind.Subscription,
            AIProviderType.Anthropic when AnthropicCredential.IsOAuthToken(provider.ApiKey) => CredentialKind.Subscription,
            _ => CredentialKind.ApiKey
        };
        return SlotFor(provider.Id.Value.ToString("D"), provider.Type, purpose, kind);
    }

    /// <summary>Describes an explicit credential slot in the current tenant scope.</summary>
    /// <param name="id">The provider or decision configuration id.</param>
    /// <param name="type">The provider protocol.</param>
    /// <param name="purpose">The operation that receives the credential.</param>
    /// <param name="kind">The credential kind used by that operation.</param>
    /// <returns>The trusted slot, if this caller has a tenant context.</returns>
    internal CredentialSlot? SlotFor(string id, AIProviderType type, CredentialPurpose purpose, CredentialKind kind) =>
        bindings.Required && services.GetService<ITenantIdAccessor>()?.Current is { Value.Length: > 0 } tenant
            ? new CredentialSlot(tenant.IsDefault ? TenantId.Default.Value : tenant.Value, id, type, purpose, kind)
            : null;

    /// <summary>Admits an exact origin and credential use before sending.</summary>
    /// <param name="target">The effective request URI.</param>
    /// <param name="slot">The trusted slot of the credential, if one exists.</param>
    /// <param name="hasCredential">Whether a credential will be used.</param>
    /// <returns>The normalized origin to use for the request and any SDK retry.</returns>
    /// <exception cref="HttpRequestException">The request does not have an approved origin or credential slot.</exception>
    internal OutboundOrigins Require(Uri target, CredentialSlot? slot, bool hasCredential) =>
        origins.TryGetDestinations(target, out var origin, out _) && bindings.Allows(slot, target, hasCredential)
            ? origin
            : throw new HttpRequestException("The provider request is not allowed by AI egress policy.");

    /// <summary>Creates a checked client with the authorized scope fixed across redirects and retries.</summary>
    /// <param name="target">The effective request URI.</param>
    /// <param name="slot">The trusted slot of the credential, if one exists.</param>
    /// <param name="hasCredential">Whether a credential will be used.</param>
    /// <param name="useSdkDeadline">Whether the calling SDK supplies the request deadline.</param>
    /// <returns>The caller-owned client backed by the shared guarded pool.</returns>
    internal HttpClient CreateClient(Uri target, CredentialSlot? slot, bool hasCredential, bool useSdkDeadline = false)
    {
        var origin = Require(target, slot, hasCredential);
        var handler = services.GetRequiredKeyedService<HttpMessageHandler>(OutboundHttpRegistration.Providers);

        // Ownership passes to HttpClient. The filter borrows, but never disposes, the shared handler.
#pragma warning disable CA2000
        var filter = new ExactOriginHandler(origin, handler);
#pragma warning restore CA2000
        return useSdkDeadline
            ? new HttpClient(filter, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan }
            : new HttpClient(filter, disposeHandler: true);
    }

    /// <summary>Creates a checked client using the host list or the provider's tenant endpoint.</summary>
    /// <param name="provider">The configured provider.</param>
    /// <param name="target">The effective request URI.</param>
    /// <param name="slot">The trusted slot of the credential, if one exists.</param>
    /// <param name="hasCredential">Whether a credential will be used.</param>
    /// <param name="useSdkDeadline">Whether the calling SDK supplies the request deadline.</param>
    /// <returns>The caller-owned client backed by a guarded pool.</returns>
    /// <exception cref="HttpRequestException">The provider or credential is not allowed at the destination.</exception>
    internal HttpClient CreateClient(ConfiguredAIProvider provider, Uri target, CredentialSlot? slot, bool hasCredential, bool useSdkDeadline = false)
    {
        if (tenants is not { Enabled: true } || origins.IsAllowed(target))
        {
            return CreateClient(target, slot, hasCredential, useSdkDeadline);
        }

        if (CurrentNamespace() is not { } ns || !tenants.TryApprove(provider, target, ns, out var origin) ||
            !CanSpendCredential(slot, ns, provider, hasCredential))
        {
            throw new HttpRequestException("The provider request is not allowed by AI egress policy.");
        }

        var handler = services.GetRequiredKeyedService<HttpMessageHandler>(OutboundHttpRegistration.TenantProviders);

        // Ownership passes to HttpClient. The filter borrows, but never disposes, the shared handler.
#pragma warning disable CA2000
        var filter = new TenantOriginHandler(this, tenants, origin, ns, provider.Id, provider.Type, handler);
#pragma warning restore CA2000
        return useSdkDeadline
            ? new HttpClient(filter, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan }
            : new HttpClient(filter, disposeHandler: true);
    }

    /// <summary>Refuses child launches before any child or local tool server is created.</summary>
    /// <param name="providerType">The provider protocol using the child.</param>
    /// <param name="target">The fixed vendor URI used by the child.</param>
    /// <param name="slot">The trusted credential slot.</param>
    /// <exception cref="HttpRequestException">Isolation was neither attested nor exempted, or the handoff is not approved.</exception>
    internal void RequireSubprocess(AIProviderType providerType, Uri target, CredentialSlot? slot)
    {
        if (!allowsSubprocesses && !unguardedSubprocessProviders.Contains(providerType))
        {
            throw new HttpRequestException("AI egress policy requires independently isolated subprocesses.");
        }

        Require(target, slot, hasCredential: true);
        if (!allowsSubprocesses)
        {
            SubprocessEgressWarnings.AllowUnguardedLaunch(services.GetRequiredService<ILogger<SubprocessEgressWarnings>>(), providerType);
        }
    }

    /// <summary>Reads the provider type for an ID-only refresh in the current caller's tenant scope.</summary>
    /// <param name="id">The provider id.</param>
    /// <returns>The stored provider, if available.</returns>
    internal async Task<ConfiguredAIProvider?> FindProviderForRefresh(AIProviderId id)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IReadModels>().GetInstanceById<ConfiguredAIProvider>((EventSourceId)id);
    }

    static bool MatchesProviderSlot(CredentialSlot? slot, string ns, ConfiguredAIProvider provider) =>
        slot is { } value && value.Namespace == ns && value.ProviderId == provider.Id.Value.ToString("D") && value.ProviderType == provider.Type;

    bool CanSpendCredential(CredentialSlot? slot, string ns, ConfiguredAIProvider provider, bool hasCredential) =>
        !bindings.Required || !hasCredential || MatchesProviderSlot(slot, ns, provider);

    string? CurrentNamespace() =>
        services.GetService<ITenantIdAccessor>()?.Current is { } tenant && !string.IsNullOrWhiteSpace(tenant.Value)
            ? tenant.IsDefault ? TenantId.Default.Value : tenant.Value
            : null;

    sealed class TenantOriginHandler(
        ProviderEgress egress,
        TenantEndpointPolicy policy,
        OutboundOrigins origin,
        string ns,
        AIProviderId id,
        AIProviderType type,
        HttpMessageHandler sharedHandler) : HttpMessageHandler
    {
        readonly HttpMessageInvoker _invoker = new(sharedHandler, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri is not { } target || !MatchesScope(target) || !await StillApproved(target))
            {
                throw new HttpRequestException("The provider request is not allowed by AI egress policy.");
            }

            request.Options.Set(OutboundHttpRegistration.ApprovedOrigin, origin);
            return await _invoker.SendAsync(request, cancellationToken);
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new NotSupportedException("AI egress requires asynchronous sending.");

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _invoker.Dispose();
            }

            base.Dispose(disposing);
        }

        bool MatchesScope(Uri target) =>
            OutboundOrigins.TryParse(target, out var requested) && requested == origin && egress.CurrentNamespace() == ns;

        async Task<bool> StillApproved(Uri target) =>
            await egress.FindProviderForRefresh(id) is { } stored && stored.Type == type && policy.TryApprove(stored, target, ns, out _);
    }

    sealed class ExactOriginHandler(OutboundOrigins origin, HttpMessageHandler sharedHandler) : HttpMessageHandler
    {
        readonly HttpMessageInvoker _invoker = new(sharedHandler, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            OutboundOrigins.TryParse(request.RequestUri, out var current) && origin == current
                ? _invoker.SendAsync(request, cancellationToken)
                : throw new HttpRequestException("The provider request changed origin.");

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _invoker.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

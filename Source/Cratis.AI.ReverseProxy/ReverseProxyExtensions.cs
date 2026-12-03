// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Egress;
using Cratis.AI.ReverseProxy.Discovery;
using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Routing;
using Cratis.AI.ReverseProxy.Transport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;
using Yarp.ReverseProxy.Transforms;

namespace Cratis.AI.ReverseProxy;

/// <summary>
/// Wires the AI reverse proxy into an ASP.NET Core application.
/// </summary>
public static class ReverseProxyExtensions
{
    const string GuardedCustomTransport = "Cratis.AI.Egress.CustomModelTransport";
    const string ProxyMode = "Cratis.AI.Egress.ProxyMode";
    const string GuardedMode = "guarded";

    /// <summary>
    /// Registers the proxy. Register an <see cref="IModelAccess"/> afterwards or the proxy lets nobody in, and register an
    /// <see cref="IModelTransport"/> to reach backends some other way than directly over HTTP.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <param name="configure">Adjusts the <see cref="ModelProxyOptions"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/> for chaining.</returns>
    public static IServiceCollection AddCratisAIReverseProxy(this IServiceCollection services, Action<ModelProxyOptions>? configure = null) =>
        AddProxy(services, configure, guarded: false);

    /// <summary>Registers standalone model discovery with checked direct HTTP connections.</summary>
    /// <param name="services">The host services.</param>
    /// <param name="configuration">The host configuration containing <c>Cratis:AI:Egress</c>.</param>
    /// <returns>The service collection with guarded discovery registered.</returns>
    public static IServiceCollection AddGuardedCratisAIModelDiscovery(this IServiceCollection services, IConfiguration configuration)
    {
        var options = new OutboundOptions(OutboundOptions.ReadSection(configuration).GetSection("AllowedOrigins"));
        if (OutboundHttpRegistration.Add(services, OutboundHttpRegistration.Discovery, options))
        {
            const string key = OutboundHttpRegistration.Discovery;
            services.AddKeyedSingleton<HttpClient>(key, (provider, _) => OutboundHttpRegistration.CreateClient(provider, key, TimeSpan.FromSeconds(5)));
            services.AddSingleton(provider => new ModelDiscovery(provider.GetRequiredKeyedService<HttpClient>(key)) { Guarded = true });
        }

        return services;
    }

    /// <summary>Registers the proxy and model discovery with checked direct HTTP connections.</summary>
    /// <param name="services">The host services.</param>
    /// <param name="configuration">The host configuration containing <c>Cratis:AI:Egress</c>.</param>
    /// <param name="configure">Adjusts the proxy options.</param>
    /// <returns>The service collection with the guarded proxy registered.</returns>
    public static IServiceCollection AddGuardedCratisAIReverseProxy(this IServiceCollection services, IConfiguration configuration, Action<ModelProxyOptions>? configure = null)
    {
        var options = new OutboundOptions(OutboundOptions.ReadSection(configuration).GetSection("AllowedOrigins"));
        if (!OutboundHttpRegistration.Add(services, OutboundHttpRegistration.Streaming, options, TimeSpan.FromMinutes(5)))
        {
            return services;
        }

        services.AddGuardedCratisAIModelDiscovery(configuration);
        const string key = OutboundHttpRegistration.Streaming;
        services.AddKeyedSingleton<HttpClient>(key, (provider, _) => OutboundHttpRegistration.CreateClient(provider, key, Timeout.InfiniteTimeSpan));
        services.AddKeyedSingleton<IModelTransport>(key, (provider, _) => new DirectModelTransport(provider.GetRequiredKeyedService<HttpClient>(key)));
        return AddProxy(services, configure, guarded: true);
    }

    /// <summary>
    /// Registers an explicitly trusted transport for the guarded proxy. The host attests that the transport checks DNS,
    /// connects only to approved addresses at its actual dialer (including a remote tunnel exit), and does not follow redirects.
    /// The supplied origin preflight does not implement those network checks.
    /// </summary>
    /// <param name="services">The host services, after registering the guarded proxy.</param>
    /// <param name="factory">Constructs the host transport with access to provider origin preflight.</param>
    /// <returns>The service collection with the attested transport registered.</returns>
    /// <exception cref="InvalidOperationException">The guarded proxy is not registered or already has a custom transport.</exception>
    public static IServiceCollection AddGuardedCratisAIModelTransport(this IServiceCollection services, Func<IServiceProvider, Func<Uri, bool>, IModelTransport> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        const string key = OutboundHttpRegistration.Streaming;
        if (!services.Any(service => service.ServiceType == typeof(Func<Uri, bool>) && Equals(service.ServiceKey, key)) ||
            services.Any(service => service.ServiceType == typeof(IModelTransport) && Equals(service.ServiceKey, GuardedCustomTransport)))
        {
            throw new InvalidOperationException("Register the guarded proxy first and configure only one guarded custom transport.");
        }

        services.AddKeyedSingleton<IModelTransport>(GuardedCustomTransport, (provider, _) =>
            factory(provider, provider.GetRequiredKeyedService<Func<Uri, bool>>(key)));
        return services;
    }

    /// <summary>
    /// Maps the proxy under its configured prefix: <c>GET /v1/models</c> answered locally, and every model request routed to
    /// the endpoint that serves its model.
    /// </summary>
    /// <param name="endpoints">The <see cref="IEndpointRouteBuilder"/>.</param>
    /// <returns>The <see cref="IEndpointConventionBuilder"/>, for example to add authorization.</returns>
    /// <exception cref="InvalidOperationException">A replacement forwarder would bypass the guarded proxy.</exception>
    public static IEndpointConventionBuilder MapCratisAIReverseProxy(this IEndpointRouteBuilder endpoints)
    {
        var services = endpoints.ServiceProvider;
        if (services.GetKeyedService<string>(ProxyMode) == GuardedMode &&
            services.GetRequiredService<IForwarderHttpClientFactory>() is not GuardedModelForwarder)
        {
            throw new InvalidOperationException("The guarded model proxy must use the checked forwarder factory.");
        }

        var options = services.GetRequiredService<ModelProxyOptions>();
        var listing = endpoints.MapGet(
            $"{options.NormalizedPrefix}/v1/models",
            (HttpContext context, IModelEndpoints models, IModelAccess access) => ModelListing.Respond(context, models, access));
        listing.CacheOutput(policy => policy.NoCache(), excludeDefaultPolicy: true);

        var proxy = endpoints.MapReverseProxy(pipeline =>
        {
            pipeline.UseMiddleware<ModelRoutingMiddleware>();
            pipeline.UseLoadBalancing();
        });

        // Pinned model listings go through YARP, so cache lookup must be disabled before its access checks run.
        proxy.CacheOutput(policy => policy.NoCache(), excludeDefaultPolicy: true);

        return new CompositeConventionBuilder(listing, proxy);
    }

    static IServiceCollection AddProxy(IServiceCollection services, Action<ModelProxyOptions>? configure, bool guarded)
    {
        OutboundHttpRegistration.RegisterSnapshot(services, ProxyMode, guarded ? GuardedMode : "legacy");
        var options = new ModelProxyOptions();
        configure?.Invoke(options);

        services.TryAddSingleton(options);
        services.TryAddSingleton<IModelEndpoints, ModelEndpoints>();
        services.TryAddSingleton<IModelAccess, DenyModelAccess>();
        if (guarded)
        {
            services.TryAddSingleton<IModelTransport>(provider => new GuardedTransport(
                ResolveGuardedTransport(provider),
                provider.GetRequiredKeyedService<Func<Uri, bool>>(OutboundHttpRegistration.Streaming)));
        }
        else
        {
            services.TryAddSingleton<IModelTransport>(_ => new DirectModelTransport());
        }

        services.TryAddSingleton<IProxyConfigProvider, ModelProxyConfigProvider>();
        services.TryAddSingleton<IForwarderHttpClientFactory, ModelForwarderHttpClientFactory>();
        services.AddReverseProxy().AddTransforms(builder =>
        {
            if (builder.Route.RouteId == ModelProxyConfigProvider.RouteId)
            {
                builder.AddRequestTransform(context =>
                {
                    if (context.HttpContext.Features.Get<ModelSelection>() is { } selection)
                    {
                        context.ProxyRequest.Options.Set(ModelSelection.RequestOption, selection);
                    }

                    return ValueTask.CompletedTask;
                });
                builder.AddResponseTransform(context =>
                {
                    // The routing middleware only forwards GETs for model listings.
                    if (HttpMethods.IsGet(context.HttpContext.Request.Method))
                    {
                        context.HttpContext.Response.Headers.CacheControl = ModelListing.NoStoreCacheControl;
                    }

                    return ValueTask.CompletedTask;
                });
            }
        });

        // AddReverseProxy registers YARP's own socket-based factory first; ours replaces it so every request goes through the transport.
        if (guarded)
        {
            services.Replace(ServiceDescriptor.Singleton<IForwarderHttpClientFactory>(CreateGuardedForwarder));
        }
        else
        {
            services.Replace(ServiceDescriptor.Singleton<IForwarderHttpClientFactory, ModelForwarderHttpClientFactory>());
        }

        services.Replace(ServiceDescriptor.Singleton<IProxyConfigProvider, ModelProxyConfigProvider>());
        return services;
    }

    static IModelTransport ResolveGuardedTransport(IServiceProvider provider) =>
        provider.GetKeyedService<IModelTransport>(GuardedCustomTransport) ??
        provider.GetRequiredKeyedService<IModelTransport>(OutboundHttpRegistration.Streaming);

    static GuardedModelForwarder CreateGuardedForwarder(IServiceProvider provider)
    {
        var expected = ResolveGuardedTransport(provider);
        if (provider.GetRequiredService<IModelTransport>() is not GuardedTransport selected || !ReferenceEquals(expected, selected.Transport))
        {
            throw new InvalidOperationException("The guarded model proxy cannot use an unregistered custom transport.");
        }

        return new(
            provider.GetRequiredService<IModelEndpoints>(),
            expected,
            provider.GetRequiredKeyedService<Func<Uri, bool>>(OutboundHttpRegistration.Streaming));
    }

    sealed class GuardedTransport(IModelTransport transport, Func<Uri, bool> isAllowed) : IModelTransport
    {
        public IModelTransport Transport => transport;

        public Task<HttpResponseMessage> Send(ModelEndpoint endpoint, HttpRequestMessage request, CancellationToken cancellationToken) =>
            ModelTransportHandler.IsBackendAllowed(endpoint, isAllowed)
                ? transport.Send(endpoint, request, cancellationToken)
                : throw new HttpRequestException("The backend origin is not allowed by AI egress policy.");
    }

    sealed class CompositeConventionBuilder(params IEndpointConventionBuilder[] builders) : IEndpointConventionBuilder
    {
        public void Add(Action<EndpointBuilder> convention)
        {
            foreach (var builder in builders)
            {
                builder.Add(convention);
            }
        }

        public void Finally(Action<EndpointBuilder> finallyConvention)
        {
            foreach (var builder in builders)
            {
                builder.Finally(finallyConvention);
            }
        }
    }
}

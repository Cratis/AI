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
    /// <summary>
    /// Registers the proxy with guarded HTTP forwarding. Register an <see cref="IModelAccess"/> afterwards or the proxy lets nobody in.
    /// Set <see cref="ModelProxyOptions.UseCustomTransport"/> and register an <see cref="IModelTransport"/> to use a different transport.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <param name="configure">Adjusts the <see cref="ModelProxyOptions"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/> for chaining.</returns>
    public static IServiceCollection AddCratisAIReverseProxy(this IServiceCollection services, Action<ModelProxyOptions>? configure = null)
    {
        var options = new ModelProxyOptions();
        configure?.Invoke(options);

        services.TryAddSingleton(options);
        services.TryAddSingleton<IModelEndpoints, ModelEndpoints>();
        services.TryAddSingleton<IModelAccess, DenyModelAccess>();
        var useCustomTransport = options.UseCustomTransport;
        if (!useCustomTransport)
        {
            OutboundHttpRegistration.Add(services);
            services.TryAddSingleton<IModelTransport>(provider => new DirectModelTransport(
                OutboundHttpRegistration.CreateStreamingClient(provider, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1))));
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
        services.Replace(ServiceDescriptor.Singleton<IForwarderHttpClientFactory>(provider => CreateForwarder(provider, useCustomTransport)));
        services.Replace(ServiceDescriptor.Singleton<IProxyConfigProvider, ModelProxyConfigProvider>());
        return services;
    }

    /// <summary>
    /// Registers standalone model discovery using the host's <c>Cratis:AI:Egress:AllowedOrigins</c> policy.
    /// Does not register or configure the reverse proxy's forwarding transport.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/> for chaining.</returns>
    public static IServiceCollection AddCratisAIModelDiscovery(this IServiceCollection services)
    {
        OutboundHttpRegistration.Add(services);
        services.TryAddKeyedSingleton<HttpClient>(OutboundHttpRegistration.Name, (provider, _) =>
        {
            var client = OutboundHttpRegistration.CreateClient(provider);
            client.Timeout = TimeSpan.FromSeconds(5);
            return client;
        });
        services.TryAddSingleton<ModelDiscovery>(provider => new(provider.GetRequiredKeyedService<HttpClient>(OutboundHttpRegistration.Name)));
        return services;
    }

    /// <summary>
    /// Maps the proxy under its configured prefix: <c>GET /v1/models</c> answered locally, and every model request routed to
    /// the endpoint that serves its model.
    /// </summary>
    /// <param name="endpoints">The <see cref="IEndpointRouteBuilder"/>.</param>
    /// <returns>The <see cref="IEndpointConventionBuilder"/>, for example to add authorization.</returns>
    public static IEndpointConventionBuilder MapCratisAIReverseProxy(this IEndpointRouteBuilder endpoints)
    {
        var options = endpoints.ServiceProvider.GetRequiredService<ModelProxyOptions>();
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

    static ModelForwarderHttpClientFactory CreateForwarder(IServiceProvider provider, bool useCustomTransport)
    {
        var transport = provider.GetRequiredService<IModelTransport>();
        if (!useCustomTransport && transport is not DirectModelTransport)
        {
            throw new InvalidOperationException($"Set {nameof(ModelProxyOptions.UseCustomTransport)} to use a custom model transport.");
        }

        return new ModelForwarderHttpClientFactory(provider.GetRequiredService<IModelEndpoints>(), transport);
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

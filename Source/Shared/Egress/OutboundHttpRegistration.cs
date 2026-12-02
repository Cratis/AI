// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Egress;

/// <summary>Registers and creates the dedicated outbound AI HTTP transport.</summary>
internal static class OutboundHttpRegistration
{
    /// <summary>The service key shared by AI and standalone discovery.</summary>
    internal const string Name = "Cratis.AI.Outbound";

    /// <summary>Registers the policy and transport once, regardless of which package registers first.</summary>
    /// <param name="services">The host service collection.</param>
    internal static void Add(IServiceCollection services)
    {
        // Both assemblies link this source. The keyed BCL contract, not an assembly-local type, identifies the registration.
        if (services.Any(service => service.ServiceType == typeof(Func<HttpClient>) && Equals(service.ServiceKey, Name)))
        {
            return;
        }

        services.AddSingleton(provider => new OutboundOptions(ResolveConfiguration(provider)));
        services.AddKeyedSingleton<Func<Uri, bool>>(Name, (provider, _) =>
        {
            var options = provider.GetRequiredService<OutboundOptions>();
            return options.IsAllowed;
        });
        services.AddOptions<StartupPolicy>()
            .Configure<OutboundOptions>((_, _) => { })
            .ValidateOnStart();
        services.AddKeyedSingleton<HttpMessageHandler>(Name, (provider, _) =>
        {
            var options = provider.GetRequiredService<OutboundOptions>();
            return CreateHandler(options, OutboundConnections.Create(options));
        });
        services.AddKeyedSingleton<Func<HttpClient>>(Name, (provider, _) =>
        {
            var handler = provider.GetRequiredKeyedService<HttpMessageHandler>(Name);
            return () => new HttpClient(handler, disposeHandler: false);
        });
    }

    /// <summary>Creates a client backed by the shared handler; an absent registration is an error.</summary>
    /// <param name="provider">The host service provider.</param>
    /// <returns>A client that the caller may dispose without disposing the shared handler.</returns>
    internal static HttpClient CreateClient(IServiceProvider provider) => provider.GetRequiredKeyedService<Func<HttpClient>>(Name)();

    /// <summary>Creates a guarded request pipeline with a checked socket connector.</summary>
    /// <param name="options">The immutable host policy.</param>
    /// <param name="connections">The checked connection opener.</param>
    /// <returns>The guarded handler.</returns>
    internal static DelegatingHandler CreateHandler(OutboundOptions options, OutboundConnections connections) => new Guard(options)
    {
        InnerHandler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
            ConnectCallback = connections.Open
        }
    };

    static IConfiguration? ResolveConfiguration(IServiceProvider provider) => provider.GetServices<IConfiguration>()
        .Distinct<IConfiguration>(ReferenceEqualityComparer.Instance)
        .SingleOrDefault();

    sealed class StartupPolicy;

    sealed class Guard(OutboundOptions options) : DelegatingHandler
    {
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new NotSupportedException("AI egress requires asynchronous sending.");

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!options.IsAllowed(request.RequestUri) || request.Headers.Contains("Host") || request.Version > HttpVersion.Version20)
            {
                throw new HttpRequestException("AI egress request is not allowed.");
            }

            // HTTP/3 uses QUIC and bypasses SocketsHttpHandler.ConnectCallback. Never permit an upgrade to it.
            if (request.VersionPolicy == HttpVersionPolicy.RequestVersionOrHigher)
            {
                request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}

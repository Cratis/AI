// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Egress;

/// <summary>Registers purpose-specific guarded HTTP handlers and constructs clients over them.</summary>
internal static class OutboundHttpRegistration
{
    /// <summary>The tenant provider HTTP handler key.</summary>
    internal const string Providers = "Cratis.AI.Egress.Providers";

    /// <summary>The tenant-approved endpoint HTTP handler key.</summary>
    internal const string TenantProviders = "Cratis.AI.Egress.TenantProviders";

    /// <summary>The deployment-owned decision engine HTTP handler key.</summary>
    internal const string Engines = "Cratis.AI.Egress.DecisionEngines";

    /// <summary>The discovery HTTP handler key.</summary>
    internal const string Discovery = "Cratis.AI.Egress.Discovery";

    /// <summary>The streaming HTTP handler key.</summary>
    internal const string Streaming = "Cratis.AI.Egress.Streaming";

    /// <summary>The request option carrying the approved tenant origin.</summary>
    internal static readonly HttpRequestOptionsKey<OutboundOrigins> ApprovedOrigin = new("Cratis.AI.Egress.ApprovedOrigin");

    /// <summary>Registers a shared handler and origin preflight for the named purpose.</summary>
    /// <param name="services">The host services.</param>
    /// <param name="key">The transport authority and purpose key.</param>
    /// <param name="options">The admitted origins for this handler.</param>
    /// <param name="lifetime">The optional connection lifetime override.</param>
    /// <returns>Whether this was the first equivalent registration.</returns>
    internal static bool Add(IServiceCollection services, string key, OutboundOptions options, TimeSpan? lifetime = null)
    {
        if (key is not (Engines or TenantProviders))
        {
            RegisterSnapshot(services, "Cratis.AI.Egress.ProviderSnapshot", options.Identity());
        }

        if (!RegisterSnapshot(services, key, options.Identity()))
        {
            return false;
        }

        if (key != TenantProviders)
        {
            services.AddKeyedSingleton<Func<Uri, bool>>(key, options.IsAllowed);
        }

        services.AddKeyedSingleton<HttpMessageHandler>(key, (_, _) => CreateHandler(options, OutboundConnections.Create(options), lifetime, requireApproval: key == TenantProviders));
        return true;
    }

    /// <summary>Records an immutable configuration identity, rejecting conflicting registration.</summary>
    /// <param name="services">The host services.</param>
    /// <param name="key">The registration identity key.</param>
    /// <param name="identity">The canonical configuration identity.</param>
    /// <returns>Whether a new snapshot was recorded.</returns>
    /// <exception cref="InvalidOperationException">An incompatible snapshot has already been recorded.</exception>
    internal static bool RegisterSnapshot(IServiceCollection services, string key, string identity)
    {
        var prior = services.SingleOrDefault(service => service.ServiceType == typeof(string) && Equals(service.ServiceKey, key));
        if (prior is not null)
        {
            return Equals(prior.KeyedImplementationInstance, identity) ? false : throw OutboundOptions.Invalid();
        }

        services.AddKeyedSingleton<string>(key, identity);
        return true;
    }

    /// <summary>Creates a caller-owned client without transferring ownership of the shared handler.</summary>
    /// <param name="services">The assembled service provider.</param>
    /// <param name="key">The checked handler key.</param>
    /// <param name="timeout">The optional operation timeout override.</param>
    /// <returns>The new client.</returns>
    internal static HttpClient CreateClient(IServiceProvider services, string key, TimeSpan? timeout = null)
    {
        var handler = services.GetRequiredKeyedService<HttpMessageHandler>(key);
        var client = new HttpClient(handler, disposeHandler: false);
        if (timeout is not null)
        {
            client.Timeout = timeout.Value;
        }

        return client;
    }

    /// <summary>Creates an owning guarded handler around the checked connector.</summary>
    /// <param name="options">The admitted HTTP origins.</param>
    /// <param name="connections">The checked numeric connection opener.</param>
    /// <param name="lifetime">The optional connection lifetime.</param>
    /// <param name="requireApproval">Whether every request needs tenant approval for its origin.</param>
    /// <returns>A handler that owns its direct sockets handler.</returns>
    internal static DelegatingHandler CreateHandler(OutboundOptions options, OutboundConnections connections, TimeSpan? lifetime = null, bool requireApproval = false) => new Guard(options, requireApproval)
    {
        InnerHandler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = lifetime ?? TimeSpan.FromMinutes(2),
            SslOptions = new SslClientAuthenticationOptions
            {
                // Chain validation must not make requests outside the checked connector.
                CertificateChainPolicy = new X509ChainPolicy
                {
                    DisableCertificateDownloads = true,
                    RevocationMode = X509RevocationMode.NoCheck
                }
            },
            ConnectCallback = connections.Open
        }
    };

    sealed class Guard(OutboundOptions options, bool requireApproval) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!IsAllowed(request) || request.Headers.Contains("Host") || request.Version > HttpVersion.Version20)
            {
                throw new HttpRequestException("AI egress request is not allowed.");
            }

            // QUIC would bypass the checked TCP connector.
            if (request.VersionPolicy == HttpVersionPolicy.RequestVersionOrHigher)
            {
                request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
            }

            return base.SendAsync(request, cancellationToken);
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new NotSupportedException("AI egress requires asynchronous sending.");

        static bool HasApproval(HttpRequestMessage request, OutboundOrigins origin) =>
            request.Options.TryGetValue(ApprovedOrigin, out var approved) && approved == origin;

        bool IsAllowed(HttpRequestMessage request) =>
            options.TryGetDestinations(request.RequestUri, out var origin, out _) &&
            (!requireApproval || HasApproval(request, origin));
    }
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Routing;

namespace Cratis.AI.ReverseProxy.Transport;

/// <summary>
/// Reaches the backend straight over HTTP - the transport to use when the proxy runs on the same machine, or the same
/// network, as the model. A tunnelling transport uses it on the far end.
/// </summary>
public sealed class DirectModelTransport : IModelTransport, IDisposable
{
    readonly HttpClient _client;

    /// <summary>
    /// Initializes a new instance of the <see cref="DirectModelTransport"/> class with its own client: no overall timeout, because
    /// a local model can think for minutes, and no redirects, because a backend that redirects is not one this proxy should
    /// follow off the machine.
    /// </summary>
    public DirectModelTransport()
    {
        Handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = System.Net.DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        _client = new HttpClient(Handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DirectModelTransport"/> class with a client the caller owns.
    /// </summary>
    /// <param name="client">The client requests are sent with. It must not time out a long generation.</param>
    public DirectModelTransport(HttpClient client) => _client = client;

    /// <summary>Gets the transport-owned handler, when the transport created its own client.</summary>
    internal SocketsHttpHandler? Handler { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Handler is not null)
        {
            _client.Dispose();
            Handler.Dispose();
        }
    }

    /// <inheritdoc/>
    public Task<HttpResponseMessage> Send(ModelEndpoint endpoint, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var protocol = request.Options.TryGetValue(ModelSelection.RequestOption, out var selection)
            ? selection.Protocol
            : ModelRequests.DetectProtocol(request.RequestUri?.AbsolutePath ?? string.Empty, request);

        // Only the path and query of the proxy's URI belong to the backend.
        request.RequestUri = new Uri($"{ModelEndpoint.NormalizeBaseAddress(endpoint.BaseUrl)}{request.RequestUri!.PathAndQuery}", UriKind.Absolute);
        request.Headers.Host = null;
        ModelRequests.Authenticate(request, endpoint, protocol);
        return _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }
}

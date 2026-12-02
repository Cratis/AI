// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Routing;

namespace Cratis.AI.ReverseProxy.Transport;

/// <summary>
/// Reaches the backend over HTTP using the host's allowed origins and destinations.
/// </summary>
public sealed class DirectModelTransport : IModelTransport, IDisposable
{
    readonly HttpClient _client;

    /// <summary>Initializes a new instance of the <see cref="DirectModelTransport"/> class.</summary>
    /// <param name="client">The owned client for streaming requests.</param>
    internal DirectModelTransport(HttpClient client) => _client = client;

    /// <inheritdoc/>
    public void Dispose() => _client.Dispose();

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

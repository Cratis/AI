// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Protocols;

namespace Cratis.AI.ReverseProxy.Transport;

/// <summary>
/// Builds the request a backend receives from the one the proxy was given, and makes sure the caller's credential never reaches
/// the backend: the backend is only ever authenticated as the endpoint's own configured key.
/// </summary>
public static class ModelRequests
{
    static readonly HashSet<string> _notForwarded = new(StringComparer.OrdinalIgnoreCase)
    {
        "authorization", "x-api-key", "host", "connection", "keep-alive", "transfer-encoding", "te", "trailer", "upgrade",
        "proxy-authorization", "proxy-authenticate", "cookie", "x-forwarded-for", "x-forwarded-host", "x-forwarded-proto",
        "x-ms-client-principal", "x-ms-client-principal-id", "x-ms-client-principal-name", "forwarded"
    };

    /// <summary>
    /// Creates the request to send to the endpoint's backend.
    /// </summary>
    /// <param name="endpoint">The <see cref="ModelEndpoint"/>.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="pathAndQuery">The path and query, starting with <c>/</c>.</param>
    /// <param name="headers">The caller's headers; the credential and hop-by-hop ones are dropped.</param>
    /// <param name="content">The body, or null.</param>
    /// <returns>The request, ready to send.</returns>
    public static HttpRequestMessage Create(ModelEndpoint endpoint, HttpMethod method, string pathAndQuery, IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers, HttpContent? content)
    {
        var request = new HttpRequestMessage(method, new Uri($"{ModelEndpoint.NormalizeBaseAddress(endpoint.BaseUrl)}{pathAndQuery}", UriKind.Absolute)) { Content = content };
        foreach (var (name, values) in headers)
        {
            if (!_notForwarded.Contains(name))
            {
                request.Headers.TryAddWithoutValidation(name, values);
            }
        }

        var separator = pathAndQuery.IndexOf('?');
        var path = separator < 0 ? pathAndQuery : pathAndQuery[..separator];
        Authenticate(request, endpoint, DetectProtocol(path, request));
        return request;
    }

    /// <summary>
    /// Removes what a backend must never receive from a request that was proxied: the caller's credential, the forwarded-identity
    /// headers and everything hop-by-hop.
    /// </summary>
    /// <param name="request">The request, changed in place.</param>
    public static void Sanitize(HttpRequestMessage request)
    {
        foreach (var name in request.Headers.Select(header => header.Key).Where(_notForwarded.Contains).ToArray())
        {
            request.Headers.Remove(name);
        }
    }

    /// <summary>
    /// Authenticates a request as the endpoint, in the form of the protocol the request is spoken in.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="endpoint">The <see cref="ModelEndpoint"/>.</param>
    public static void Authenticate(HttpRequestMessage request, ModelEndpoint endpoint) =>
        Authenticate(request, endpoint, DetectProtocol(request.RequestUri?.AbsolutePath ?? string.Empty, request));

    /// <summary>Detects the protocol from the request path and headers.</summary>
    /// <param name="path">The original protocol path.</param>
    /// <param name="request">The request.</param>
    /// <returns>The detected protocol.</returns>
    internal static AIProtocol DetectProtocol(string path, HttpRequestMessage request) =>
        AIProtocols.Detect(path, request.Headers.Contains(AIProtocols.AnthropicVersionHeader));

    /// <summary>Sets the endpoint credential for the selected protocol.</summary>
    /// <param name="request">The request.</param>
    /// <param name="endpoint">The endpoint whose credential to use.</param>
    /// <param name="protocol">The selected protocol.</param>
    internal static void Authenticate(HttpRequestMessage request, ModelEndpoint endpoint, AIProtocol protocol)
    {
        request.Headers.Remove("Authorization");
        request.Headers.Remove("x-api-key");
        if (string.IsNullOrEmpty(endpoint.ApiKey))
        {
            return;
        }

        if (protocol == AIProtocol.Anthropic)
        {
            request.Headers.TryAddWithoutValidation("x-api-key", endpoint.ApiKey);
        }
        else
        {
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {endpoint.ApiKey}");
        }
    }
}

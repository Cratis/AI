// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.AI.ReverseProxy.Endpoints;
using Cratis.AI.ReverseProxy.Routing;

namespace Cratis.AI.ReverseProxy.Transport;

/// <summary>
/// The handler YARP sends every proxied request through. It checks the placeholder host against the authorized endpoint and
/// gives that endpoint to the <see cref="IModelTransport"/> instead of resolving the placeholder through DNS.
/// </summary>
/// <param name="endpoints">The <see cref="IModelEndpoints"/>.</param>
/// <param name="transport">The <see cref="IModelTransport"/>.</param>
public class ModelTransportHandler(IModelEndpoints endpoints, IModelTransport transport) : HttpMessageHandler
{
    /// <summary>Optional preflight for the selected backend origin prior to transport handoff.</summary>
    internal Func<Uri, bool>? IsAllowed { get; init; }

    /// <summary>Checks the configured backend address, not the YARP placeholder URI.</summary>
    /// <param name="endpoint">The selected backend.</param>
    /// <param name="isAllowed">The origin check.</param>
    /// <returns>Whether the backend has an allowed HTTP origin.</returns>
    internal static bool IsBackendAllowed(ModelEndpoint endpoint, Func<Uri, bool> isAllowed) =>
        Uri.TryCreate(ModelEndpoint.NormalizeBaseAddress(endpoint.BaseUrl), UriKind.Absolute, out var destination) && isAllowed(destination);

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!request.Options.TryGetValue(ModelSelection.RequestOption, out var selection) || !MatchesDestination(request.RequestUri, selection) ||
            !selection.IsCurrent(endpoints))
        {
            return new HttpResponseMessage(HttpStatusCode.BadGateway) { RequestMessage = request, ReasonPhrase = "The endpoint is no longer available" };
        }

        if (IsAllowed is not null && !IsBackendAllowed(selection.Endpoint, IsAllowed))
        {
            return Denied(request);
        }

        ModelRequests.Sanitize(request);
        try
        {
            var response = await transport.Send(selection.Endpoint, request, cancellationToken);
            response.Headers.Remove("Set-Cookie");
            return response;
        }
        catch (HttpRequestException exception)
        {
            return IsAllowed is null
                ? new HttpResponseMessage(HttpStatusCode.BadGateway) { RequestMessage = request, ReasonPhrase = exception.Message.ReplaceLineEndings(" ") }
                : Denied(request);
        }
    }

    static HttpResponseMessage Denied(HttpRequestMessage request) =>
        new(HttpStatusCode.BadGateway) { RequestMessage = request, ReasonPhrase = "The checked backend connection failed" };

    static bool MatchesDestination(Uri? uri, ModelSelection selection) =>
        uri is { IsAbsoluteUri: true } && ModelEndpointHosts.TryGetEndpointId(uri.Host, out var id) && id == selection.Endpoint.Id;
}

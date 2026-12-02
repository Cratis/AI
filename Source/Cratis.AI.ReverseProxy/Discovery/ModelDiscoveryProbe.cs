// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;
using Cratis.AI.Egress;
using Cratis.AI.ReverseProxy.Protocols;

namespace Cratis.AI.ReverseProxy.Discovery;

/// <summary>Probes a backend for its model listing in the protocols the proxy supports.</summary>
/// <param name="client">The client used for the probes.</param>
internal sealed class ModelDiscoveryProbe(HttpClient client)
{
    /// <summary>Discovers the models served at the backend address.</summary>
    /// <param name="root">The normalized backend base URI.</param>
    /// <param name="apiKey">The backend credential, if configured.</param>
    /// <param name="cancellationToken">Cancels the probes.</param>
    /// <returns>The discovered models or a reason discovery failed.</returns>
    public async Task<DiscoveryResult> Probe(Uri root, string apiKey, CancellationToken cancellationToken)
    {
        if (!TryCreateProbeUris(root, out var listUri, out var tagsUri))
        {
            return DiscoveryResult.Unreachable("The model listing address must stay at the configured backend origin");
        }

        var listing = await GetListing(listUri, apiKey, withAnthropicHeaders: false, cancellationToken);
        if (listing.Result is { } result)
        {
            return result;
        }

        var anthropic = await GetListing(listUri, apiKey, withAnthropicHeaders: true, cancellationToken);
        if (anthropic.Result is not null)
        {
            return anthropic.Result;
        }

        if (!CredentialRefused(listing.Status) && await GetNativeListing(tagsUri, apiKey, cancellationToken) is { } native)
        {
            return native;
        }

        return ProbeFailure(root, listing.Status, anthropic.Status, listing.Failure);
    }

    static DiscoveryResult ProbeFailure(Uri root, HttpStatusCode? status, HttpStatusCode? anthropicStatus, string failure)
    {
        if (CredentialRefused(status) || CredentialRefused(anthropicStatus))
        {
            return DiscoveryResult.Unreachable("It answered, but refused the credential - set the API key it expects");
        }

        return DiscoveryResult.Unreachable(status is null
            ? $"Nothing answered at {root}: {failure}"
            : $"It answered {(int)status.Value}, which is not a model list - check the address and port");
    }

    static bool TryCreateProbeUris(Uri root, out Uri listing, out Uri tags)
    {
        listing = tags = null!;
        return OutboundOrigins.TryParse(root, out var origin) &&
            TryCreateProbeUri(root, origin, "/v1/models", out listing) &&
            TryCreateProbeUri(root, origin, "/api/tags", out tags);
    }

    static bool TryCreateProbeUri(Uri root, OutboundOrigins origin, string suffix, out Uri probe) =>
        Uri.TryCreate(root, $"{root.AbsolutePath.TrimEnd('/')}{suffix}", out probe!) &&
        OutboundOrigins.TryParse(probe, out var probeOrigin) && probeOrigin == origin;

    static DiscoveryResult? RedirectFailure(HttpStatusCode? status) => status is { } code && (int)code is >= 300 and < 400
        ? DiscoveryResult.Unreachable("The backend redirected the model probe; use its final address instead")
        : null;

    static bool CredentialRefused(HttpStatusCode? status) => status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

    async Task<(DiscoveryResult? Result, HttpStatusCode? Status, string Failure)> GetListing(
        Uri uri, string apiKey, bool withAnthropicHeaders, CancellationToken cancellationToken)
    {
        var (status, body, failure) = await Get(uri, apiKey, withAnthropicHeaders, cancellationToken);
        var result = RedirectFailure(status) ?? (status == HttpStatusCode.OK && body is not null ? ModelDiscovery.ParseListing(body) : null);
        return (result, status, failure);
    }

    async Task<DiscoveryResult?> GetNativeListing(Uri uri, string apiKey, CancellationToken cancellationToken)
    {
        var native = await Get(uri, apiKey, withAnthropicHeaders: false, cancellationToken);
        return RedirectFailure(native.Status) ??
            (native.Status == HttpStatusCode.OK && native.Body is { } tags ? ModelDiscovery.ParseOllamaTags(tags) : null);
    }

    async Task<(HttpStatusCode? Status, string? Body, string Failure)> Get(Uri uri, string apiKey, bool withAnthropicHeaders, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (withAnthropicHeaders)
        {
            request.Headers.TryAddWithoutValidation(AIProtocols.AnthropicVersionHeader, AIProtocols.DefaultAnthropicVersion);
            if (!string.IsNullOrEmpty(apiKey))
            {
                request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
            }
        }
        else if (!string.IsNullOrEmpty(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            var body = response.StatusCode == HttpStatusCode.OK ? await response.Content.ReadAsStringAsync(cancellationToken) : null;
            return (response.StatusCode, body, string.Empty);
        }
        catch (HttpRequestException exception)
        {
            return (null, null, exception.InnerException?.Message ?? exception.Message);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, null, "it did not answer in time");
        }
    }
}

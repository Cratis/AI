// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;
using Cratis.AI.ReverseProxy.Protocols;

namespace Cratis.AI.ReverseProxy.Discovery;

/// <summary>Probes a backend for its model listing in the protocols the proxy supports.</summary>
/// <param name="client">The client used for the probes.</param>
internal sealed class ModelDiscoveryProbe(HttpClient client)
{
    /// <summary>Whether to retain the original authority across all fallback probes.</summary>
    internal bool Guarded { get; init; }

    /// <summary>Discovers the models served at the backend address.</summary>
    /// <param name="root">The normalized backend base URI.</param>
    /// <param name="apiKey">The backend credential, if configured.</param>
    /// <param name="cancellationToken">Cancels the probes.</param>
    /// <returns>The discovered models or a reason discovery failed.</returns>
    public async Task<DiscoveryResult> Probe(Uri root, string apiKey, CancellationToken cancellationToken)
    {
        var listUri = ProbeUri(root, "v1/models");
        var listing = await GetListing(listUri, apiKey, withAnthropicHeaders: false, cancellationToken);
        if (listing.Result is not null || IsGuardedRedirect(listing.Status))
        {
            return listing.Result ?? DiscoveryResult.Unreachable("The backend redirected the request");
        }

        var anthropic = await GetListing(listUri, apiKey, withAnthropicHeaders: true, cancellationToken);
        if (anthropic.Result is not null || IsGuardedRedirect(anthropic.Status))
        {
            return anthropic.Result ?? DiscoveryResult.Unreachable("The backend redirected the request");
        }

        if (!CredentialRefused(listing.Status) && await GetNativeListing(root, apiKey, cancellationToken) is { } native)
        {
            return native;
        }

        if (CredentialRefused(listing.Status) || CredentialRefused(anthropic.Status))
        {
            return DiscoveryResult.Unreachable("It answered, but refused the credential - set the API key it expects");
        }

        return DiscoveryResult.Unreachable(listing.Status is null
            ? (Guarded ? listing.Failure : $"Nothing answered at {root}: {listing.Failure}")
            : $"It answered {(int)listing.Status.Value}, which is not a model list - check the address and port");
    }

    static bool CredentialRefused(HttpStatusCode? status) => status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

    async Task<(DiscoveryResult? Result, HttpStatusCode? Status, string Failure)> GetListing(
        Uri uri, string apiKey, bool withAnthropicHeaders, CancellationToken cancellationToken)
    {
        var (status, body, failure) = await Get(uri, apiKey, withAnthropicHeaders, cancellationToken);
        var result = status == HttpStatusCode.OK && body is not null ? ModelDiscovery.ParseListing(body) : null;
        return (result, status, failure);
    }

    async Task<DiscoveryResult?> GetNativeListing(Uri root, string apiKey, CancellationToken cancellationToken)
    {
        var native = await Get(ProbeUri(root, "api/tags"), apiKey, withAnthropicHeaders: false, cancellationToken);
        return native.Status == HttpStatusCode.OK && native.Body is { } tags ? ModelDiscovery.ParseOllamaTags(tags) : null;
    }

    bool IsGuardedRedirect(HttpStatusCode? status) => Guarded && (int?)status is >= 300 and < 400;

    Uri ProbeUri(Uri root, string path) => Guarded
        ? new Uri($"{root.GetLeftPart(UriPartial.Authority)}{root.AbsolutePath.TrimEnd('/')}/{path}")
        : new Uri(root, $"{root.AbsolutePath.TrimEnd('/')}/{path}");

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
            return (response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken), string.Empty);
        }
        catch (HttpRequestException exception)
        {
            return (null, null, Guarded ? "the checked connection failed" : exception.InnerException?.Message ?? exception.Message);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, null, "it did not answer in time");
        }
    }
}

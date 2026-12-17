// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.AI.Common;
using Cratis.AI.Egress;
using Cratis.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.AvailableModels;

/// <summary>
/// Defines the single HTTP reader every vendor's model listing goes through.
/// </summary>
public interface IModelCatalogReader
{
    /// <summary>
    /// Reads a model catalog from a vendor endpoint.
    /// </summary>
    /// <param name="url">The catalog URL to read.</param>
    /// <param name="headers">The authentication headers the vendor expects.</param>
    /// <returns>The model names the catalog lists - empty when the endpoint cannot be read.</returns>
    Task<IEnumerable<ModelName>> Read(string url, IEnumerable<KeyValuePair<string, string>> headers);
}

/// <summary>
/// Represents an implementation of <see cref="IModelCatalogReader"/>. Every vendor Direct talks to
/// publishes its catalog in the same <c>{ "data": [ { "id": ... } ] }</c> shape OpenAI established -
/// Anthropic and Azure deployment listings included - so one reader serves all of them, the same
/// observation Studio's <c>ModelCatalogReader</c> is built on. A failure of any kind - a non-success
/// status, a timeout, an unparseable body - is logged and thrown as <see cref="ModelCatalogUnavailable"/>,
/// so discovery records it as its own outcome and the catalog pass keeps retrying, rather than a
/// dead credential being stamped as "publishes no models" and believed for the staleness window.
/// </summary>
/// <param name="httpClientFactory">Creates the <see cref="HttpClient"/> requests are sent with.</param>
/// <param name="logger">The logger.</param>
[Singleton]
public class ModelCatalogReader(IHttpClientFactory httpClientFactory, ILogger<ModelCatalogReader> logger) : IModelCatalogReader
{
    static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

    /// <summary>Gets the host egress authority when the package is opted in.</summary>
    internal ProviderEgress? Egress { get; init; }

    /// <inheritdoc/>
    public Task<IEnumerable<ModelName>> Read(string url, IEnumerable<KeyValuePair<string, string>> headers) =>
        ReadFor(url, headers, null);

    /// <summary>Reads a catalog using the provider slot when binding is enabled.</summary>
    /// <param name="url">The catalog address.</param>
    /// <param name="headers">The headers sent to the catalog.</param>
    /// <param name="provider">The configured provider, if known.</param>
    /// <returns>The vendor model names.</returns>
    /// <exception cref="ModelCatalogUnavailable">The catalog was not accessible.</exception>
    internal async Task<IEnumerable<ModelName>> ReadFor(string url, IEnumerable<KeyValuePair<string, string>> headers, ConfiguredAIProvider? provider)
    {
        var display = Egress is null ? url : "the configured provider";
        try
        {
            var sendHeaders = Egress is null ? headers : headers.ToArray();
            var slot = Egress is null || provider is null
                ? null
                : Egress.SlotFor(
                    provider.Id.Value.ToString("D"),
                    provider.Type,
                    CredentialPurpose.Listing,
                    provider.Type == AIProviderType.Copilot ? CredentialKind.Subscription : CredentialKind.ApiKey);
            using var httpClient = Egress is null
                ? httpClientFactory.CreateClient()
                : provider is null
                    ? Egress.CreateClient(new Uri(url), slot, hasCredential: sendHeaders.Any())
                    : Egress.CreateClient(provider, new Uri(url), slot, hasCredential: sendHeaders.Any());
            httpClient.Timeout = _timeout;

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            foreach (var header in sendHeaders)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            using var response = await httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                logger.CatalogAnsweredWithStatus(display, (int)response.StatusCode);
                throw new ModelCatalogUnavailable(display, (int)response.StatusCode);
            }

            var catalog = JsonSerializer.Deserialize<Catalog>(
                await response.Content.ReadAsStringAsync(),
                JsonSerializerOptions.Web);
            return [.. (catalog?.Data ?? [])
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Id))
                .Select(entry => new ModelName(entry.Id))];
        }
        catch (Exception exception) when (exception
            is HttpRequestException
            or OperationCanceledException
            or JsonException
            or NotSupportedException
            or InvalidOperationException
            or UriFormatException)
        {
            logger.CouldNotReadCatalog(
                DisplayNameFor(provider?.Type),
                exception.GetType().Name,
                (int?)(exception as HttpRequestException)?.StatusCode);
            throw new ModelCatalogUnavailable(display, exception);
        }
    }

    static string DisplayNameFor(AIProviderType? providerType) => providerType switch
    {
        AIProviderType.AzureOpenAI => "Azure OpenAI",
        AIProviderType.OpenAICompatible => "OpenAI-compatible gateway",
        AIProviderType.ZAI => "Z.ai",
        AIProviderType.Copilot => "GitHub Copilot",
        AIProviderType type => type.ToString(),
        _ => "the configured provider"
    };

    sealed record Catalog(IEnumerable<CatalogEntry>? Data);

    sealed record CatalogEntry(string Id);
}

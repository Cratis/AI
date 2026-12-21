// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.AI.Egress;
using Cratis.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cratis.AI.Providers.Anthropic;

/// <summary>
/// Talks to Anthropic's OAuth endpoints for a Claude subscription: builds the address a person signs
/// in at, exchanges the code Anthropic shows them for a credential, and refreshes that credential.
/// </summary>
public interface IClaudeSubscriptionTokens
{
    /// <summary>
    /// Builds a new authorization: the address to sign in at and the proof that redeems its code.
    /// </summary>
    /// <returns>The authorization.</returns>
    ClaudeAuthorization BeginSignIn();

    /// <summary>
    /// Exchanges the code Anthropic showed the person for a credential.
    /// </summary>
    /// <param name="authorization">The authorization the person signed in through.</param>
    /// <param name="code">The authorization code, without the state Anthropic appends to it.</param>
    /// <param name="cancellationToken">Cancels the exchange.</param>
    /// <returns>The credential, or <see langword="null"/> when Anthropic refused the code.</returns>
    Task<ClaudeSubscriptionCredential?> CompleteSignIn(ClaudeAuthorization authorization, string code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Spends a credential's refresh token for a new access token and the rotated refresh token.
    /// </summary>
    /// <param name="credential">The credential to refresh.</param>
    /// <param name="cancellationToken">Cancels the exchange.</param>
    /// <returns>The replacement, or <see langword="null"/> when Anthropic refused it.</returns>
    Task<ClaudeSubscriptionCredential?> Refresh(ClaudeSubscriptionCredential credential, CancellationToken cancellationToken = default);
}

/// <summary>
/// A sign-in that has been offered to somebody. The verifier never leaves the server: the address
/// carries only its hash, and the code Anthropic shows is worthless without it.
/// </summary>
/// <param name="AuthorizationUrl">Where the person signs in.</param>
/// <param name="State">The value Anthropic hands back beside the code, to tie the code to this sign-in.</param>
/// <param name="Verifier">The PKCE verifier that redeems the code.</param>
public record ClaudeAuthorization(string AuthorizationUrl, string State, string Verifier);

/// <summary>
/// The default <see cref="IClaudeSubscriptionTokens"/>. It signs in as the Claude Code client, which
/// is what the worker sessions spending the credential run, and uses Anthropic's copy-code redirect:
/// a server has no browser to receive a redirect, so Anthropic shows the code and the person pastes it.
/// </summary>
/// <param name="httpClientFactory">Creates HTTP clients.</param>
/// <param name="logger">The logger.</param>
[Singleton]
public class ClaudeSubscriptionTokens(IHttpClientFactory httpClientFactory, ILogger<ClaudeSubscriptionTokens> logger) : IClaudeSubscriptionTokens
{
    /// <summary>
    /// Where a person signs in to their Claude account.
    /// </summary>
    public const string AuthorizeUrl = "https://claude.ai/oauth/authorize";

    /// <summary>
    /// Where codes and refresh tokens are exchanged.
    /// </summary>
    public const string TokenUrl = "https://platform.claude.com/v1/oauth/token";

    /// <summary>
    /// The redirect that shows the person the code to paste rather than sending it to a local port.
    /// </summary>
    public const string RedirectUrl = "https://platform.claude.com/oauth/code/callback";

    /// <summary>
    /// The public OAuth client Claude Code signs in as.
    /// </summary>
    const string ClientId = "9d1c250a-e61b-44d9-88ed-5944d1962f5e";

    /// <summary>
    /// What the credential may be used for: running Claude Code sessions and completions, and reading
    /// the account's profile and usage.
    /// </summary>
    const string Scopes = "org:create_api_key user:profile user:inference user:sessions:claude_code user:mcp_servers user:file_upload";

    /// <summary>
    /// Anthropic's stated lifetime is the most a token can be trusted for; five minutes are taken off
    /// so a token is never sent in the last moments of its life.
    /// </summary>
    static readonly TimeSpan _expirySafety = TimeSpan.FromMinutes(5);

    /// <summary>Gets the checked egress authority for package-managed requests, if opted in.</summary>
    internal ProviderEgress? Egress { get; init; }

    /// <inheritdoc/>
    public ClaudeAuthorization BeginSignIn()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var state = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var query = string.Join('&', new Dictionary<string, string>
        {
            ["code"] = "true",
            ["client_id"] = ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = RedirectUrl,
            ["scope"] = Scopes,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
            ["state"] = state
        }.Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"));

        return new($"{AuthorizeUrl}?{query}", state, verifier);
    }

    /// <inheritdoc/>
    public Task<ClaudeSubscriptionCredential?> CompleteSignIn(ClaudeAuthorization authorization, string code, CancellationToken cancellationToken = default) =>
        Exchange(
            new JsonObject
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = ClientId,
                ["code"] = code,
                ["state"] = authorization.State,
                ["redirect_uri"] = RedirectUrl,
                ["code_verifier"] = authorization.Verifier
            },
            null,
            cancellationToken);

    /// <inheritdoc/>
    public Task<ClaudeSubscriptionCredential?> Refresh(ClaudeSubscriptionCredential credential, CancellationToken cancellationToken = default) =>
        Exchange(
            new JsonObject
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = ClientId,
                ["refresh_token"] = credential.Refresh
            },
            credential,
            cancellationToken);

    static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    async Task<ClaudeSubscriptionCredential?> Exchange(JsonObject request, ClaudeSubscriptionCredential? refreshing, CancellationToken cancellationToken)
    {
        try
        {
            // The endpoint is fixed and product-owned; the body carries the secret, so no provider
            // credential slot is involved.
            using var httpClient = Egress is null
                ? httpClientFactory.CreateClient(VendorHttpClient.Name)
                : Egress.CreateClient(new Uri(TokenUrl), null, hasCredential: false);
            using var content = new StringContent(request.ToJsonString(), Encoding.UTF8, "application/json");
            using var response = await httpClient.PostAsync(TokenUrl, content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // Never log the body: an error answer may echo the code or token that was sent.
                logger.ExchangeRejected(refreshing is null ? "sign-in" : "refresh", (int)response.StatusCode);
                return null;
            }

            var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken)) as JsonObject;
            var access = body?["access_token"]?.GetValue<string>();
            var refresh = body?["refresh_token"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(refresh) || body?["expires_in"] is not { } expiresIn)
            {
                // A refresh that answers without the rotated refresh token must not be accepted:
                // storing the old one back leaves a credential Anthropic has already retired.
                logger.ExchangeIncomplete(refreshing is null ? "sign-in" : "refresh");
                return null;
            }

            var expires = DateTimeOffset.UtcNow.AddSeconds(expiresIn.GetValue<long>()).Subtract(_expirySafety).ToUnixTimeMilliseconds();
            return new(access, refresh, expires);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or FormatException or InvalidOperationException)
        {
            logger.ExchangeFailed(refreshing is null ? "sign-in" : "refresh", exception);
            return null;
        }
    }
}

/// <summary>
/// Log messages for <see cref="ClaudeSubscriptionTokens"/>.
/// </summary>
internal static partial class ClaudeSubscriptionTokensLog
{
    [LoggerMessage(LogLevel.Warning, "Anthropic refused the Claude subscription {Exchange} with HTTP {StatusCode}")]
    internal static partial void ExchangeRejected(this ILogger logger, string exchange, int statusCode);

    [LoggerMessage(LogLevel.Warning, "Anthropic answered the Claude subscription {Exchange} without an access token, refresh token and lifetime")]
    internal static partial void ExchangeIncomplete(this ILogger logger, string exchange);

    [LoggerMessage(LogLevel.Warning, "The Claude subscription {Exchange} could not be completed")]
    internal static partial void ExchangeFailed(this ILogger logger, string exchange, Exception exception);
}

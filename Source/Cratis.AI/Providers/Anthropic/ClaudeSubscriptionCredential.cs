// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cratis.AI.Providers.Anthropic;

/// <summary>
/// The credential a Claude sign-in produces: a short-lived access token (<c>sk-ant-oat…</c>), the
/// refresh token that mints the next one, and when the access token runs out.
/// <para>
/// It is stored in the provider's API key field as the same JSON record Pi keeps in
/// <c>~/.pi/agent/auth.json</c> (<c>{"type":"oauth","access":…,"refresh":…,"expires":…}</c>), so a
/// record copied from there works as well as one Cratis AI signed in itself. Everything that spends
/// the credential reads the access token through <see cref="AnthropicCredential.Normalize"/>; only
/// the refresh path reads the refresh token.
/// </para>
/// </summary>
/// <param name="Access">The access token - an ordinary Claude OAuth token, sent as a bearer token.</param>
/// <param name="Refresh">The refresh token. Anthropic rotates it on every refresh.</param>
/// <param name="Expires">When the access token runs out, in Unix milliseconds.</param>
public record ClaudeSubscriptionCredential(string Access, string Refresh, long Expires)
{
    /// <summary>
    /// How long a refreshed access token must still have to run before it is handed out. A worker
    /// session is given only the access token and cannot refresh it, so a token with half an hour
    /// left would end a long session halfway through. Refreshing early is free: Anthropic issues
    /// tokens that last eight hours.
    /// </summary>
    public static readonly TimeSpan MinimumRemainingLifetime = TimeSpan.FromHours(4);

    /// <summary>
    /// Gets when the access token runs out.
    /// </summary>
    public DateTimeOffset ExpiresAt => DateTimeOffset.FromUnixTimeMilliseconds(Expires);

    /// <summary>
    /// Whether the credential is a Claude sign-in record rather than an API key or a setup token.
    /// </summary>
    /// <param name="apiKey">The stored credential, already revealed.</param>
    /// <returns><see langword="true"/> when it is shaped as a sign-in record.</returns>
    /// <remarks>An unreleased encrypted value is never a record, so this does not throw for one.</remarks>
    public static bool IsRecord(AIProviderApiKey apiKey) => apiKey.Value.AsSpan().TrimStart().StartsWith("{");

    /// <summary>
    /// Reads a stored sign-in record.
    /// </summary>
    /// <param name="apiKey">The stored credential, already revealed.</param>
    /// <returns>The credential, or <see langword="null"/> when it is not a complete sign-in record.</returns>
    public static ClaudeSubscriptionCredential? TryParse(AIProviderApiKey apiKey)
    {
        if (!IsRecord(apiKey))
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(apiKey.ForUse()) is not JsonObject record)
            {
                return null;
            }

            var access = record["access"]?.GetValue<string>();
            var refresh = record["refresh"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(refresh) || record["expires"] is not { } expires)
            {
                return null;
            }

            return new(access.Trim(), refresh.Trim(), expires.GetValue<long>());
        }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the access token should be replaced before it is used.
    /// </summary>
    /// <param name="margin">The configured refresh margin.</param>
    /// <param name="now">The current time.</param>
    /// <returns><see langword="true"/> when it runs out within the larger of the margin and <see cref="MinimumRemainingLifetime"/>.</returns>
    public bool NeedsRefresh(TimeSpan margin, DateTimeOffset now) =>
        ExpiresAt - now <= (margin > MinimumRemainingLifetime ? margin : MinimumRemainingLifetime);

    /// <summary>
    /// Converts the credential to the form it is stored in.
    /// </summary>
    /// <returns>The stored form.</returns>
    public AIProviderApiKey ToApiKey() =>
        new(new JsonObject
        {
            ["type"] = "oauth",
            ["access"] = Access,
            ["refresh"] = Refresh,
            ["expires"] = Expires
        }.ToJsonString());
}

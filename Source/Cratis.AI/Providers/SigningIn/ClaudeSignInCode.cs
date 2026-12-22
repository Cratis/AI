// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Providers.SigningIn;

/// <summary>
/// Reads the code a person pastes after signing in to their Claude subscription.
/// </summary>
public static class ClaudeSignInCode
{
    /// <summary>
    /// Reads the code and, when it is there, the state it was issued for.
    /// </summary>
    /// <param name="pasted">What was pasted: <c>code#state</c> as Anthropic shows it, the whole address Anthropic sent the person to, or the code alone.</param>
    /// <returns>The code and the state; either is <see langword="null"/> when it is not there.</returns>
    public static (string? Code, string? State) Parse(string? pasted)
    {
        var value = (pasted ?? string.Empty).Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Query.Length > 1)
        {
            return FromQuery(uri.Query[1..]);
        }

        if (value.Contains('#'))
        {
            var parts = value.Split('#', 2);
            return (parts[0].Trim(), parts[1].Trim());
        }

        return value.Contains("code=") ? FromQuery(value) : (value, null);
    }

    static (string? Code, string? State) FromQuery(string query)
    {
        var values = query.Split('&')
            .Select(pair => pair.Split('=', 2))
            .Where(pair => pair.Length == 2)
            .GroupBy(pair => pair[0])
            .ToDictionary(group => group.Key, group => Uri.UnescapeDataString(group.First()[1]));
        return (values.GetValueOrDefault("code"), values.GetValueOrDefault("state"));
    }
}

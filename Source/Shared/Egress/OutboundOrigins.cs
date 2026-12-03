// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;

namespace Cratis.AI.Egress;

/// <summary>The exact origin of an effective HTTP request or deployment entry.</summary>
/// <param name="Scheme">The normalized HTTP or HTTPS scheme.</param>
/// <param name="Host">The canonical numeric or IDN ASCII host.</param>
/// <param name="Port">The effective port, even when implicit in the URI.</param>
internal readonly record struct OutboundOrigins(string Scheme, string Host, int Port)
{
    /// <summary>Parses the origin of an effective URI, allowing a path and query.</summary>
    /// <param name="uri">The effective request or base URI.</param>
    /// <param name="origin">The canonical origin on success.</param>
    /// <returns>Whether the URI identifies an unambiguous HTTP origin.</returns>
    internal static bool TryParse(Uri? uri, out OutboundOrigins origin) => TryParse(uri, out origin, out _);

    /// <summary>Parses a pathless origin from deployment configuration.</summary>
    /// <param name="value">The configured origin.</param>
    /// <param name="origin">The canonical origin on success.</param>
    /// <returns>Whether the entry is a valid origin.</returns>
    internal static bool TryParseEntry(string? value, out OutboundOrigins origin)
    {
        origin = default;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !TryParse(uri, out var parsed, out var delimiter))
        {
            return false;
        }

        // Check the original text, not the path after Uri has removed dot segments.
        if (delimiter >= 0 && uri.OriginalString.AsSpan(delimiter) is not "/")
        {
            return false;
        }

        origin = parsed;
        return true;
    }

    static bool TryParse(Uri? uri, out OutboundOrigins origin, out int delimiter)
    {
        origin = default;
        delimiter = -1;
        if (uri is not { IsAbsoluteUri: true, Scheme: "http" or "https", Port: >= 1 and <= 65535 } || !HasWellFormedText(uri))
        {
            return false;
        }

        var original = uri.OriginalString;
        var start = uri.Scheme.Length + 3;
        delimiter = original.IndexOfAny(['/', '?'], start);
        var authority = original.AsSpan(start, (delimiter < 0 ? original.Length : delimiter) - start);
        if (!TryReadAuthority(uri, authority, out var host))
        {
            return false;
        }

        origin = new(uri.Scheme, host, uri.Port);
        return true;
    }

    static bool HasWellFormedText(Uri uri) =>
        uri.OriginalString.StartsWith($"{uri.Scheme}://", StringComparison.OrdinalIgnoreCase) &&
        !uri.OriginalString.Any(IsForbiddenCharacter);

    static bool IsForbiddenCharacter(char character) => char.IsControl(character) || char.IsWhiteSpace(character) || character is '\\' or '#';

    static bool TryReadAuthority(Uri uri, ReadOnlySpan<char> authority, out string host)
    {
        host = string.Empty;
        if (authority.IndexOfAny('@', '%') >= 0)
        {
            return false;
        }

        var hostLength = uri.HostNameType == UriHostNameType.IPv6 ? authority.IndexOf(']') + 1 : authority.IndexOf(':');
        hostLength = hostLength < 0 ? authority.Length : hostLength;
        return IsValidPort(authority[hostLength..], uri.Port) && TryReadHost(uri, authority[..hostLength], out host);
    }

    static bool IsValidPort(ReadOnlySpan<char> suffix, int effectivePort) =>
        suffix.IsEmpty || (suffix[0] == ':' && int.TryParse(suffix[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port == effectivePort);

    static bool TryReadHost(Uri uri, ReadOnlySpan<char> rawHost, out string host)
    {
        host = string.Empty;
        switch (uri.HostNameType)
        {
            case UriHostNameType.IPv4:
                host = uri.IdnHost;
                return rawHost.SequenceEqual(host);
            case UriHostNameType.IPv6:
                return TryReadIpv6Host(rawHost, uri, out host);
            case UriHostNameType.Dns:
                return TryReadDnsHost(rawHost, uri, out host);
            default:
                return false;
        }
    }

    static bool TryReadIpv6Host(ReadOnlySpan<char> rawHost, Uri uri, out string host)
    {
        host = string.Empty;
        if (rawHost.Length < 3 || rawHost[0] != '[' || !IPAddress.TryParse(rawHost[1..^1], out var address))
        {
            return false;
        }

        host = address.ToString();
        return IPAddress.TryParse(uri.IdnHost, out var parsedAddress) && address.Equals(parsedAddress);
    }

    static bool TryReadDnsHost(ReadOnlySpan<char> rawHost, Uri uri, out string host)
    {
        host = string.Empty;
        try
        {
            host = new IdnMapping { UseStd3AsciiRules = true }.GetAscii(rawHost.ToString()).ToLowerInvariant();
            return host.Length <= 253 && !host.EndsWith('.') && host.Equals(uri.IdnHost, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

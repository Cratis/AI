// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;

namespace Cratis.AI.Egress;

/// <summary>Classifies numeric destinations and validates explicit per-origin pins.</summary>
internal static class OutboundDestinations
{
    // IANA Special-Purpose Address Registries (IPv4/IPv6, RFC 6890), plus Azure platform infrastructure.
    // IPv6 is allowlisted to global unicast before subtracting its special-purpose and transition ranges.
    static readonly IPNetwork[] _forbiddenIpv4 = Networks(
        "0.0.0.0/8",
        "10.0.0.0/8",
        "100.64.0.0/10",
        "127.0.0.0/8",
        "169.254.0.0/16",
        "172.16.0.0/12",
        "192.0.0.0/24",
        "192.0.2.0/24",
        "192.31.196.0/24",
        "192.52.193.0/24",
        "192.88.99.0/24",
        "192.168.0.0/16",
        "192.175.48.0/24",
        "198.18.0.0/15",
        "198.51.100.0/24",
        "203.0.113.0/24",
        "224.0.0.0/3",
        "168.63.129.16/32");
    static readonly IPNetwork[] _forbiddenIpv6 = Networks("2001::/23", "2001:db8::/32", "2002::/16", "2620:4f:8000::/48", "3ffe::/16", "3fff::/20");
    static readonly IPNetwork[] _localExceptions = Networks("10.0.0.0/8", "127.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "::1/128", "fd00::/8");
    static readonly IPNetwork _globalIpv6 = IPNetwork.Parse("2000::/3");
    static readonly IPAddress _ipv6Metadata = IPAddress.Parse("fd00:ec2::254");

    /// <summary>Represents a mapped address in the IPv4 family before comparing or connecting.</summary>
    /// <param name="address">The numeric address.</param>
    /// <returns>The canonical address.</returns>
    internal static IPAddress Canonicalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    /// <summary>Detects a nonzero IPv6 scope before address normalization.</summary>
    /// <param name="address">The numeric address.</param>
    /// <returns>Whether the address has a scope.</returns>
    internal static bool HasScope(IPAddress address) => address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0;

    /// <summary>Checks a canonical address against explicit pins or the public-destination policy.</summary>
    /// <param name="address">The canonical address.</param>
    /// <param name="pins">The origin's validated pins.</param>
    /// <returns>Whether the address is allowed.</returns>
    internal static bool IsAllowed(IPAddress address, IReadOnlyList<IPNetwork> pins) =>
        pins.Count == 0 ? IsPublic(new(address, MaxPrefix(address))) : pins.Any(pin => pin.Contains(address));

    /// <summary>Parses an exact address in a range eligible for host approval.</summary>
    /// <param name="text">The configured pin.</param>
    /// <param name="pin">The validated network on success.</param>
    /// <returns>Whether the pin is valid.</returns>
    internal static bool TryParsePin(string? text, out IPNetwork pin)
    {
        pin = default;
        if (string.IsNullOrEmpty(text) || text.Any(IsForbiddenPinCharacter))
        {
            return false;
        }

        if (!TryReadNetwork(text, out var network) || !CanPin(network))
        {
            return false;
        }

        pin = network;
        return true;
    }

    static bool CanPin(IPNetwork network)
    {
        return network.PrefixLength == MaxPrefix(network.BaseAddress) &&
            !network.BaseAddress.Equals(_ipv6Metadata) &&
            (IsPublic(network) || _localExceptions.Any(range => Covers(range, network)));
    }

    static bool IsForbiddenPinCharacter(char character) => char.IsControl(character) || char.IsWhiteSpace(character) || character is '%' or '[' or ']';

    static int MaxPrefix(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;

    static bool TryReadNetwork(string text, out IPNetwork network)
    {
        network = default;
        var slash = text.IndexOf('/');
        var literal = slash < 0 ? text : text[..slash];
        if (!IPAddress.TryParse(literal, out var address) || IsAmbiguousIpv4(address, literal))
        {
            return false;
        }

        if (slash < 0)
        {
            address = Canonicalize(address);
            network = new(address, MaxPrefix(address));
            return true;
        }

        return TryReadCidr(text, address, out network);
    }

    static bool IsAmbiguousIpv4(IPAddress address, string literal) => address.AddressFamily == AddressFamily.InterNetwork && address.ToString() != literal;

    static bool TryReadCidr(string text, IPAddress address, out IPNetwork network)
    {
        network = default;
        if (!IPNetwork.TryParse(text, out var parsed) || !parsed.BaseAddress.Equals(address))
        {
            return false;
        }

        if (!address.IsIPv4MappedToIPv6)
        {
            network = parsed;
            return true;
        }

        if (parsed.PrefixLength < 96)
        {
            return false;
        }

        network = new(address.MapToIPv4(), parsed.PrefixLength - 96);
        return true;
    }

    static bool IsPublic(IPNetwork network) => network.BaseAddress.AddressFamily == AddressFamily.InterNetwork
        ? !_forbiddenIpv4.Any(range => Overlaps(range, network))
        : Covers(_globalIpv6, network) && !_forbiddenIpv6.Any(range => Overlaps(range, network));

    static bool Covers(IPNetwork outer, IPNetwork inner) => outer.PrefixLength <= inner.PrefixLength && outer.Contains(inner.BaseAddress);

    static bool Overlaps(IPNetwork first, IPNetwork second) => Covers(first, second) || Covers(second, first);

    static IPNetwork[] Networks(params string[] values) => Array.ConvertAll(values, IPNetwork.Parse);
}

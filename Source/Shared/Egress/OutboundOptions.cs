// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.Configuration;

namespace Cratis.AI.Egress;

/// <summary>An immutable snapshot of the host's outbound AI policy.</summary>
internal sealed class OutboundOptions
{
    const string AllowedOriginsKey = "Cratis:AI:Egress:AllowedOrigins";
    readonly FrozenDictionary<OutboundOrigins, IPNetwork[]> _allowed = FrozenDictionary<OutboundOrigins, IPNetwork[]>.Empty;

    /// <summary>Validates and stores the configured origin entries, or denies all if none are provided.</summary>
    /// <param name="configuration">The host configuration, if present.</param>
    internal OutboundOptions(IConfiguration? configuration)
    {
        if (configuration?.GetSection(AllowedOriginsKey) is not { } section)
        {
            return;
        }

        var allowed = new Dictionary<OutboundOrigins, IPNetwork[]>();
        foreach (var entry in ReadList(section))
        {
            var origin = ReadOrigin(entry);
            var destinations = ReadList(entry.GetSection("Destinations")).Select(ReadPin).ToArray();
            if (RequiresPins(origin, destinations) || !allowed.TryAdd(origin, destinations))
            {
                throw InvalidPolicy();
            }
        }

        _allowed = allowed.ToFrozenDictionary();
    }

    /// <summary>Checks an effective URI against the origin policy before every send.</summary>
    /// <param name="effectiveUri">The URI that would be sent.</param>
    /// <returns>Whether the origin is allowed.</returns>
    internal bool IsAllowed(Uri? effectiveUri) => TryGetDestinations(effectiveUri, out _, out _);

    /// <summary>Finds the approved destination policy for the effective URI.</summary>
    /// <param name="effectiveUri">The URI that would be sent.</param>
    /// <param name="origin">The checked origin on success.</param>
    /// <param name="destinations">The explicit pins; an empty list permits only public addresses.</param>
    /// <returns>Whether the origin is allowed.</returns>
    internal bool TryGetDestinations(Uri? effectiveUri, out OutboundOrigins origin, out IReadOnlyList<IPNetwork> destinations)
    {
        if (OutboundOrigins.TryParse(effectiveUri, out origin) && _allowed.TryGetValue(origin, out var allowed))
        {
            destinations = allowed;
            return true;
        }

        destinations = [];
        return false;
    }

    static OutboundOrigins ReadOrigin(IConfigurationSection entry)
    {
        var section = entry.GetSection("Origin");
        if (HasInvalidEntryShape(entry) || section.GetChildren().Any())
        {
            throw InvalidPolicy();
        }

        return OutboundOrigins.TryParseEntry(section.Value, out var origin) ? origin : throw InvalidPolicy();
    }

    static bool HasInvalidEntryShape(IConfigurationSection entry) => entry.Value is not null || entry.GetChildren().Any(child =>
        !string.Equals(child.Key, "Origin", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(child.Key, "Destinations", StringComparison.OrdinalIgnoreCase));

    static bool RequiresPins(OutboundOrigins origin, IPNetwork[] destinations) => origin.Scheme == "http" && destinations.Length == 0;

    static IEnumerable<IConfigurationSection> ReadList(IConfigurationSection section)
    {
        var children = section.GetChildren().ToArray();

        // Configuration providers can represent an explicit empty list as an empty scalar.
        if (section.Value is { } value && (value.Length > 0 || children.Length > 0))
        {
            throw InvalidPolicy();
        }

        foreach (var child in children)
        {
            if (!int.TryParse(child.Key, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                throw InvalidPolicy();
            }

            yield return child;
        }
    }

    static IPNetwork ReadPin(IConfigurationSection section) =>
        !section.GetChildren().Any() && OutboundDestinations.TryParsePin(section.Value, out var pin) ? pin : throw InvalidPolicy();

    static InvalidOperationException InvalidPolicy() => new($"Invalid or conflicting AI egress policy under {AllowedOriginsKey}.");
}

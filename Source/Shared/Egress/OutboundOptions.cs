// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.Configuration;

namespace Cratis.AI.Egress;

/// <summary>An immutable set of approved origins for one outbound authority.</summary>
internal sealed class OutboundOptions
{
    /// <summary>The configuration root for the opt-in egress settings.</summary>
    internal const string SectionName = "Cratis:AI:Egress";
    readonly FrozenDictionary<OutboundOrigins, IPNetwork[]> _origins;
    readonly bool _permitsUnlisted;

    /// <summary>Validates and snapshots the configured origins and optional address pins.</summary>
    /// <param name="section">The origin entries for this authority.</param>
    /// <exception cref="InvalidOperationException">An origin, pin or field is invalid.</exception>
    internal OutboundOptions(IConfigurationSection section)
        : this(section, false)
    {
    }

    /// <summary>Snapshots origins using host-list or tenant endpoint rules.</summary>
    /// <param name="section">The origin entries for this authority.</param>
    /// <param name="permitsUnlisted">Whether unlisted HTTPS origins may use public addresses.</param>
    /// <param name="extraEntryFields">Additional permitted field names on each entry.</param>
    internal OutboundOptions(IConfigurationSection section, bool permitsUnlisted, params string[] extraEntryFields)
    {
        _permitsUnlisted = permitsUnlisted;
        string[] fields = ["Origin", "Destinations", .. extraEntryFields];
        var entries = new Dictionary<OutboundOrigins, IPNetwork[]>();
        foreach (var entry in List(section))
        {
            RequireFields(entry, fields);
            if (!OutboundOrigins.TryParseEntry(Scalar(entry, "Origin"), out var origin))
            {
                throw Invalid();
            }

            var pins = List(entry.GetSection("Destinations")).Select(ReadPin).ToArray();
            var requiresPins = permitsUnlisted || origin.Scheme == "http";
            if (requiresPins && pins.Length == 0)
            {
                throw Invalid();
            }

            if (pins.Distinct().Count() != pins.Length || !entries.TryAdd(origin, pins))
            {
                throw Invalid();
            }
        }

        _origins = entries.ToFrozenDictionary();
    }

    /// <summary>Reads and validates the top-level egress setting names.</summary>
    /// <param name="configuration">The host configuration.</param>
    /// <returns>The egress section.</returns>
    /// <exception cref="InvalidOperationException">The section contains unsupported settings.</exception>
    internal static IConfigurationSection ReadSection(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        RequireFields(section, "AllowedOrigins", "DecisionEngineOrigins", "RequireCredentialBinding", "CredentialBindings", "AllowNetworkIsolatedSubprocesses", "UnguardedSubprocessProviders", "TenantEndpoints");
        return section;
    }

    /// <summary>Rejects scalars and unsupported fields in a configuration record.</summary>
    /// <param name="section">The configuration record.</param>
    /// <param name="fields">The permitted field names.</param>
    /// <exception cref="InvalidOperationException">An unexpected field or value was supplied.</exception>
    internal static void RequireFields(IConfigurationSection section, params string[] fields)
    {
        if (section.Value is not null || section.GetChildren().Any(child => !fields.Contains(child.Key, StringComparer.OrdinalIgnoreCase)))
        {
            throw Invalid();
        }
    }

    /// <summary>Reads a setting that must not have child fields.</summary>
    /// <param name="section">The configuration record.</param>
    /// <param name="name">The name of the entry.</param>
    /// <returns>The value, if supplied.</returns>
    /// <exception cref="InvalidOperationException">The entry has child fields.</exception>
    internal static string? Scalar(IConfigurationSection section, string name)
    {
        var child = section.GetSection(name);
        return child.GetChildren().Any() ? throw Invalid() : child.Value;
    }

    /// <summary>Reads an optional switch, rejecting malformed values.</summary>
    /// <param name="section">The configuration record.</param>
    /// <param name="name">The switch name.</param>
    /// <returns>Whether the switch was enabled.</returns>
    /// <exception cref="InvalidOperationException">The configured switch is not a Boolean.</exception>
    internal static bool Switch(IConfigurationSection section, string name) => Scalar(section, name) is { } value &&
        (bool.TryParse(value, out var enabled) ? enabled : throw Invalid());

    /// <summary>Enumerates the entries in a configuration array.</summary>
    /// <param name="section">The configuration array.</param>
    /// <returns>The entries in configuration order.</returns>
    /// <exception cref="InvalidOperationException">The array contains a scalar or a non-index entry.</exception>
    internal static IEnumerable<IConfigurationSection> List(IConfigurationSection section)
    {
        var children = section.GetChildren().ToArray();
        if (section.Value is { } value && (value.Length != 0 || children.Length != 0))
        {
            throw Invalid();
        }

        foreach (var child in children)
        {
            if (!int.TryParse(child.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || child.Key != index.ToString(CultureInfo.InvariantCulture))
            {
                throw Invalid();
            }

            yield return child;
        }
    }

    /// <summary>Reports invalid policy without disclosing configuration values.</summary>
    /// <returns>A sanitized configuration exception.</returns>
    internal static InvalidOperationException Invalid() => new($"Invalid or conflicting settings under {SectionName}.");

    /// <summary>Tests a request origin without resolving it.</summary>
    /// <param name="uri">The request URI.</param>
    /// <returns>Whether its origin is registered.</returns>
    internal bool IsAllowed(Uri? uri) => TryGetDestinations(uri, out _, out _);

    /// <summary>Checks whether the normalized origin has an entry.</summary>
    /// <param name="origin">The normalized origin.</param>
    /// <returns>Whether the origin is registered.</returns>
    internal bool Contains(OutboundOrigins origin) => _origins.ContainsKey(origin);

    /// <summary>Finds the exact origin and its address pins, if allowed.</summary>
    /// <param name="uri">The effective URI.</param>
    /// <param name="origin">The normalized origin on success.</param>
    /// <param name="destinations">The pins on success; empty means only public addresses are allowed.</param>
    /// <returns>Whether the URI identifies an allowed origin.</returns>
    internal bool TryGetDestinations(Uri? uri, out OutboundOrigins origin, out IReadOnlyList<IPNetwork> destinations)
    {
        if (OutboundOrigins.TryParse(uri, out origin) && _origins.TryGetValue(origin, out var pins))
        {
            destinations = pins;
            return true;
        }

        destinations = [];
        return _permitsUnlisted && origin.Scheme == "https";
    }

    /// <summary>Returns an order-independent identity for comparing registrations.</summary>
    /// <returns>A canonical identity for the snapshot.</returns>
    internal string Identity() => (_permitsUnlisted ? "unlisted-https\n" : string.Empty) + string.Join('\n', _origins.Select(entry =>
        string.Create(CultureInfo.InvariantCulture, $"{entry.Key.Scheme} {entry.Key.Host} {entry.Key.Port} {string.Join(',', entry.Value.Select(pin => pin.ToString()).Order(StringComparer.Ordinal))}")).Order(StringComparer.Ordinal));

    static IPNetwork ReadPin(IConfigurationSection section) =>
        !section.GetChildren().Any() && OutboundDestinations.TryParsePin(section.Value, out var pin) ? pin : throw Invalid();
}

// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using Cratis.AI.Providers;
using Microsoft.Extensions.Configuration;

namespace Cratis.AI.Egress;

/// <summary>Checks provider endpoints against the host's tenant egress settings.</summary>
internal sealed class TenantEndpointPolicy
{
    static readonly FrozenSet<AIProviderType> _endpointTypes = new[]
    {
        AIProviderType.AzureOpenAI, AIProviderType.OpenAICompatible, AIProviderType.ZAI
    }.ToFrozenSet();

    readonly FrozenSet<AIProviderType> _allowedTypes;
    readonly FrozenDictionary<OutboundOrigins, FrozenSet<string>> _pinnedNamespaces;

    /// <summary>Validates and snapshots the tenant endpoint settings.</summary>
    /// <param name="egress">The host egress configuration.</param>
    /// <param name="hostOrigins">The host-wide provider origins.</param>
    internal TenantEndpointPolicy(IConfigurationSection egress, OutboundOptions hostOrigins)
    {
        var section = egress.GetSection("TenantEndpoints");
        OutboundOptions.RequireFields(section, "Enabled", "ProviderTypes", "PinnedOrigins");
        Enabled = OutboundOptions.Switch(section, "Enabled");
        _allowedTypes = ReadProviderTypes(section.GetSection("ProviderTypes"));
        var pinnedOrigins = section.GetSection("PinnedOrigins");
        Destinations = new OutboundOptions(pinnedOrigins, true, "Namespaces");
        _pinnedNamespaces = ReadPinnedNamespaces(pinnedOrigins, hostOrigins);
    }

    /// <summary>Gets whether tenant endpoint approval is enabled.</summary>
    internal bool Enabled { get; }

    /// <summary>Gets the connection-time address policy for tenant origins.</summary>
    internal OutboundOptions Destinations { get; }

    /// <summary>Returns the canonical policy identity.</summary>
    /// <returns>The registration identity.</returns>
    internal string Identity() => $"{Enabled}\n{string.Join(',', _allowedTypes.Order())}\n{Destinations.Identity()}\n\n" +
        string.Join('\n', _pinnedNamespaces.Select(entry =>
            $"{entry.Key}\t{string.Join('\t', entry.Value.Order(StringComparer.Ordinal))}").Order(StringComparer.Ordinal));

    /// <summary>Checks that an effective request uses the provider's approved origin.</summary>
    /// <param name="provider">The configured provider.</param>
    /// <param name="target">The effective request URI.</param>
    /// <param name="namespace">The current tenant namespace.</param>
    /// <param name="origin">The approved origin on success.</param>
    /// <returns>Whether the request is eligible for tenant endpoint approval.</returns>
    internal bool TryApprove(ConfiguredAIProvider provider, Uri target, string @namespace, out OutboundOrigins origin)
    {
        origin = default;
        if (!Enabled || !_allowedTypes.Contains(provider.Type) ||
            provider.Endpoint is not { } endpoint || endpoint == AIProviderEndpoint.NotSet ||
            !Uri.TryCreate(endpoint.Value, UriKind.Absolute, out var configured) || !OutboundOrigins.TryParse(configured, out var stored) ||
            !Destinations.TryGetDestinations(target, out var requested, out _) || requested != stored ||
            (_pinnedNamespaces.TryGetValue(requested, out var namespaces) && !namespaces.Contains(@namespace)))
        {
            return false;
        }

        origin = requested;
        return true;
    }

    static FrozenSet<AIProviderType> ReadProviderTypes(IConfigurationSection section)
    {
        var types = new HashSet<AIProviderType>();
        foreach (var entry in OutboundOptions.List(section))
        {
            var type = ReadEnum<AIProviderType>(entry);
            if (!_endpointTypes.Contains(type) || !types.Add(type))
            {
                throw OutboundOptions.Invalid();
            }
        }

        return types.Count == 0 ? _endpointTypes : types.ToFrozenSet();
    }

    static FrozenDictionary<OutboundOrigins, FrozenSet<string>> ReadPinnedNamespaces(IConfigurationSection section, OutboundOptions hostOrigins)
    {
        var pinned = new Dictionary<OutboundOrigins, FrozenSet<string>>();
        foreach (var entry in OutboundOptions.List(section))
        {
            var namespaces = ReadNamespaces(entry.GetSection("Namespaces"));
            if (!OutboundOrigins.TryParseEntry(OutboundOptions.Scalar(entry, "Origin"), out var origin) || hostOrigins.Contains(origin))
            {
                throw OutboundOptions.Invalid();
            }

            pinned.Add(origin, namespaces);
        }

        return pinned.ToFrozenDictionary();
    }

    static FrozenSet<string> ReadNamespaces(IConfigurationSection section)
    {
        var entries = OutboundOptions.List(section).Select(NonBlank).ToArray();
        var namespaces = entries.ToFrozenSet(StringComparer.Ordinal);
        return namespaces.Count > 0 && namespaces.Count == entries.Length ? namespaces : throw OutboundOptions.Invalid();
    }

    static string NonBlank(IConfigurationSection entry) =>
        !entry.GetChildren().Any() && entry.Value is { Length: > 0 } value && !value.Any(char.IsWhiteSpace) && !value.Any(char.IsControl)
            ? value
            : throw OutboundOptions.Invalid();

    static TEnum ReadEnum<TEnum>(IConfigurationSection entry)
        where TEnum : struct, Enum
    {
        var text = entry.GetChildren().Any() ? throw OutboundOptions.Invalid() : entry.Value;
        return Enum.TryParse<TEnum>(text, ignoreCase: true, out var value) && string.Equals(text, Enum.GetName(value), StringComparison.OrdinalIgnoreCase)
            ? value
            : throw OutboundOptions.Invalid();
    }
}

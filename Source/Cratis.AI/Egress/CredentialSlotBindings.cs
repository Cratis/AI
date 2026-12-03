// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using Cratis.AI.Decisions;
using Cratis.AI.Providers;
using Microsoft.Extensions.Configuration;

namespace Cratis.AI.Egress;

/// <summary>Immutable host approval of exact credential slot and origin pairs.</summary>
internal sealed class CredentialSlotBindings
{
    readonly FrozenSet<(CredentialSlot Slot, OutboundOrigins Origin)> _approved;

    /// <summary>Validates and snapshots the host's bindings.</summary>
    /// <param name="section">The egress configuration section.</param>
    /// <param name="providers">The permitted tenant provider origins.</param>
    /// <exception cref="InvalidOperationException">An entry is invalid or duplicated.</exception>
    internal CredentialSlotBindings(IConfigurationSection section, OutboundOptions providers)
    {
        Required = OutboundOptions.Switch(section, "RequireCredentialBinding");
        var approved = new HashSet<(CredentialSlot, OutboundOrigins)>();
        foreach (var entry in OutboundOptions.List(section.GetSection("CredentialBindings")))
        {
            OutboundOptions.RequireFields(entry, "Namespace", "ProviderId", "Purpose", "ProviderType", "Origin", "CredentialKind");
            var type = ReadEnum<AIProviderType>(entry, "ProviderType");
            var id = ProviderId(type, OutboundOptions.Scalar(entry, "ProviderId"));
            var slot = new CredentialSlot(
                NonBlank(entry, "Namespace"),
                id,
                type,
                ReadEnum<CredentialPurpose>(entry, "Purpose"),
                OutboundOptions.Scalar(entry, "CredentialKind") is null ? CredentialKind.ApiKey : ReadEnum<CredentialKind>(entry, "CredentialKind"));
            if (!OutboundOrigins.TryParseEntry(OutboundOptions.Scalar(entry, "Origin"), out var origin) ||
                !providers.Contains(origin) || !approved.Add((slot, origin)))
            {
                throw OutboundOptions.Invalid();
            }
        }

        _approved = approved.ToFrozenSet();
    }

    /// <summary>Gets whether a credentialed send needs an approved slot.</summary>
    internal bool Required { get; }

    /// <summary>Checks a credential handoff without consulting or retaining the credential value.</summary>
    /// <param name="slot">The slot supplied by the trusted caller, if known.</param>
    /// <param name="target">The actual request URI.</param>
    /// <param name="hasCredential">Whether a credential will be attached to the request.</param>
    /// <returns>Whether this use is approved independently of destination admission.</returns>
    internal bool Allows(CredentialSlot? slot, Uri target, bool hasCredential) => !Required || !hasCredential ||
        (slot is { } known && OutboundOrigins.TryParse(target, out var origin) && _approved.Contains((known, origin)));

    /// <summary>Returns an order-independent identity for the immutable binding settings.</summary>
    /// <returns>The snapshot's identity.</returns>
    internal string Identity() => Required.ToString() + '\n' + string.Join('\n', _approved.Select(entry =>
        $"{entry.Slot.Namespace}\t{entry.Slot.ProviderId}\t{entry.Slot.ProviderType}\t{entry.Slot.Purpose}\t{entry.Slot.CredentialKind}\t{entry.Origin}").Order(StringComparer.Ordinal));

    static string NonBlank(IConfigurationSection section, string field) =>
        OutboundOptions.Scalar(section, field) is { Length: > 0 } value && !value.Any(char.IsWhiteSpace) && !value.Any(char.IsControl)
            ? value
            : throw OutboundOptions.Invalid();

    static string ProviderId(AIProviderType type, string? raw)
    {
        if (type == AIProviderType.DecisionEngine && raw == DecisionEngineId.Default.Value)
        {
            return raw;
        }

        return type != AIProviderType.DecisionEngine && Guid.TryParseExact(raw, "D", out var id) && id != Guid.Empty
            ? id.ToString("D")
            : throw OutboundOptions.Invalid();
    }

    static TEnum ReadEnum<TEnum>(IConfigurationSection entry, string field)
        where TEnum : struct, Enum
    {
        var text = OutboundOptions.Scalar(entry, field);
        return Enum.TryParse<TEnum>(text, ignoreCase: true, out var value) && string.Equals(text, Enum.GetName(value), StringComparison.OrdinalIgnoreCase)
            ? value
            : throw OutboundOptions.Invalid();
    }
}

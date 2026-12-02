// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using Cratis.AI.Egress;
using Cratis.AI.Providers.Anthropic;
using Cratis.AI.Providers.OpenAI;
using Cratis.AI.Providers.ZAI;
using Cratis.Chronicle.EventSequences;
using Cratis.Chronicle.EventSequences.Concurrency;
using Cratis.Monads;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.AI.Providers;

/// <summary>
/// Records the provider type, credential kind, and destination approved for the accompanying completion credential revision.
/// </summary>
/// <param name="Binding">The non-secret binding.</param>
[EventType]
public record AIProviderCredentialBound(string Binding);

/// <summary>
/// Records the destination approved for the accompanying usage credential revision.
/// </summary>
/// <param name="Binding">The non-secret binding.</param>
[EventType]
public record AIProviderUsageCredentialBound(string Binding);

/// <summary>
/// Validates and records approval for a specific provider credential revision.
/// </summary>
internal static class CredentialBinding
{
    /// <summary>The fixed origin for Anthropic credentials.</summary>
    internal const string AnthropicOrigin = "https://api.anthropic.com";

    /// <summary>
    /// Checks the completion credential against its current destination.
    /// </summary>
    /// <param name="provider">The current provider.</param>
    /// <param name="endpoint">The effective endpoint to compare.</param>
    /// <returns>Whether the revision is approved for the endpoint.</returns>
    internal static bool Matches(ConfiguredAIProvider provider, AIProviderEndpoint endpoint) =>
        !string.IsNullOrEmpty(provider.CompletionCredentialBinding) &&
        Matches(provider.CompletionCredentialBinding, provider.Type, Target(provider.Type, endpoint, provider.StoredApiKey), Kind(provider.Type, provider.StoredApiKey));

    /// <summary>
    /// Checks the usage credential against its reporting destination.
    /// </summary>
    /// <param name="provider">The current provider.</param>
    /// <returns>Whether its usage credential has a matching approval.</returns>
    internal static bool MatchesUsage(ConfiguredAIProvider provider) =>
        Matches(provider.UsageCredentialBinding, provider.Type, UsageTarget(provider.Type), "Usage");

    /// <summary>
    /// Gets the canonical HTTP origin, or an empty value for invalid input.
    /// </summary>
    /// <param name="target">The effective outbound address.</param>
    /// <returns>The canonical origin or an empty value.</returns>
    internal static string CanonicalOrigin(string target) =>
        Uri.TryCreate(target, UriKind.Absolute, out var uri) && OutboundOrigins.TryParse(uri, out var origin)
            ? string.Create(CultureInfo.InvariantCulture, $"{origin.Scheme}://{origin.Host}:{origin.Port}")
            : string.Empty;

    /// <summary>
    /// Checks whether the deployment allows this destination.
    /// </summary>
    /// <param name="target">The effective outbound address.</param>
    /// <param name="services">Provides the deployment destination policy.</param>
    /// <param name="origin">The canonical origin.</param>
    /// <returns>Whether the destination is allowed.</returns>
    internal static bool TryApprove(string target, IServiceProvider services, out string origin)
    {
        origin = CanonicalOrigin(target);
        return origin.Length > 0 && services.GetRequiredKeyedService<Func<Uri, bool>>(OutboundHttpRegistration.Name)(new Uri(target));
    }

    /// <summary>
    /// Captures the keyed stream revision and reads its current provider.
    /// </summary>
    /// <param name="id">The provider stream identity.</param>
    /// <param name="eventLog">The authoritative event log.</param>
    /// <param name="readModels">Provides the passive configuration.</param>
    /// <returns>The scope and current provider configuration.</returns>
    internal static async Task<(ConcurrencyScope Scope, ConfiguredAIProvider? Current)> Read(
        EventSourceId id, IEventLog eventLog, IReadModels readModels)
    {
        // Capture the keyed log tail before the passive read. A later append may be visible to the
        // read, but it will then also invalidate this scope before this command can write.
        var scope = await Capture(id, eventLog);
        var current = await readModels.GetInstanceById<ConfiguredAIProvider>(id);
        return (scope, current);
    }

    /// <summary>
    /// Captures an authoritative upper bound for appending to the keyed stream.
    /// </summary>
    /// <param name="id">The stream identity.</param>
    /// <param name="eventLog">The authoritative event log.</param>
    /// <returns>A scope that refuses any newer fact in this stream.</returns>
    internal static async Task<ConcurrencyScope> Capture(EventSourceId id, IEventLog eventLog)
    {
        var tail = await eventLog.GetTailSequenceNumber(eventSourceId: id);
        return new(tail.IsActualValue ? tail : EventSequenceNumber.BeforeFirst, EventSourceId: id);
    }

    static ConcurrencyScope Empty(EventSourceId id) => new(EventSequenceNumber.BeforeFirst, EventSourceId: id);

    /// <summary>
    /// Creates one scoped append for the facts of the same credential revision.
    /// </summary>
    /// <param name="id">The stream identity.</param>
    /// <param name="scope">The concurrency check for the stream.</param>
    /// <param name="events">The ordered events to append together.</param>
    /// <returns>The scoped batch.</returns>
    internal static EventsWithConcurrencyScopes Batch(EventSourceId id, ConcurrencyScope scope, IEnumerable<object> events) =>
        new(events.Select(@event => new EventForEventSourceId(id, @event)).ToArray(), [new(id, scope)]);

    /// <summary>
    /// Approves and adds the first credential revision on a new provider stream.
    /// </summary>
    /// <param name="type">The type of provider being added.</param>
    /// <param name="endpoint">The configured endpoint.</param>
    /// <param name="key">The credential being added.</param>
    /// <param name="services">Provides the deployment destination policy.</param>
    /// <param name="facts">Creates the facts that record the approved credential.</param>
    /// <returns>The new provider identity and scoped events, or a validation error.</returns>
    internal static Result<(AIProviderId, EventsWithConcurrencyScopes), ValidationResult> Add(
        AIProviderType type,
        AIProviderEndpoint endpoint,
        AIProviderApiKey key,
        IServiceProvider services,
        Func<AIProviderApiKey, IEnumerable<object>> facts)
    {
        var id = AIProviderId.New();
        var result = Set(id, type, endpoint, key, null, Empty(id), services, facts);
        return result.Match<Result<(AIProviderId, EventsWithConcurrencyScopes), ValidationResult>>(
            events => (id, events), error => error);
    }

    /// <summary>
    /// Approves and records the replacement or explicitly retained completion credential.
    /// </summary>
    /// <param name="id">The provider stream identity.</param>
    /// <param name="type">The provider type after the change.</param>
    /// <param name="endpoint">The configured endpoint.</param>
    /// <param name="key">The replacement credential, or an empty value to keep the approved credential.</param>
    /// <param name="current">The current provider, if one exists.</param>
    /// <param name="scope">The concurrency check for the stream.</param>
    /// <param name="services">Provides the deployment destination policy.</param>
    /// <param name="facts">Creates the facts that record the approved credential.</param>
    /// <returns>The scoped events, or a validation error.</returns>
    internal static Result<EventsWithConcurrencyScopes, ValidationResult> Set(
        EventSourceId id,
        AIProviderType type,
        AIProviderEndpoint endpoint,
        AIProviderApiKey key,
        ConfiguredAIProvider? current,
        ConcurrencyScope scope,
        IServiceProvider services,
        Func<AIProviderApiKey, IEnumerable<object>> facts)
    {
        var replacement = !string.IsNullOrWhiteSpace(key?.Value);
        if (!replacement && current is not null)
        {
            if (!Matches(current, endpoint))
            {
                return ValidationResult.Error("Enter the API key again to approve it for this endpoint");
            }

            key = current.StoredApiKey;
        }

        if (string.IsNullOrWhiteSpace(key?.Value))
        {
            key = AIProviderApiKey.NotSet;
        }

        var kind = Kind(type, key);
        if (string.Equals(kind, "Invalid", StringComparison.Ordinal))
        {
            return ValidationResult.Error("A credential for this provider is required");
        }

        if (!TryApprove(Target(type, endpoint, key), services, out var origin))
        {
            return ValidationResult.Error("The provider destination is not approved");
        }

        return Batch(id, scope, [.. facts(key), new AIProviderCredentialBound(For(type, kind, origin))]);
    }

    /// <summary>
    /// Approves and records a separate usage credential.
    /// </summary>
    /// <param name="id">The provider stream identity.</param>
    /// <param name="type">The current provider type.</param>
    /// <param name="key">The reporting credential being set.</param>
    /// <param name="scope">The concurrency check for the stream.</param>
    /// <param name="services">Provides the deployment destination policy.</param>
    /// <param name="fact">The event that records the usage credential.</param>
    /// <returns>The scoped events, or a validation error.</returns>
    internal static Result<EventsWithConcurrencyScopes, ValidationResult> SetUsage(
        EventSourceId id,
        AIProviderType type,
        AIProviderApiKey key,
        ConcurrencyScope scope,
        IServiceProvider services,
        object fact)
    {
        if (string.IsNullOrWhiteSpace(key?.Value) || !TryApprove(UsageTarget(type), services, out var origin))
        {
            return ValidationResult.Error("The usage credential or reporting destination is not approved");
        }

        return Batch(id, scope, [fact, new AIProviderUsageCredentialBound(For(type, "Usage", origin))]);
    }

    static string For(AIProviderType type, string kind, string origin) => $"{type}|{kind}|{origin}";

    static bool Matches(string binding, AIProviderType type, string target, string kind)
    {
        var origin = CanonicalOrigin(target);
        return kind != "Invalid" && origin.Length > 0 && string.Equals(binding, For(type, kind, origin), StringComparison.Ordinal);
    }

    static string Kind(AIProviderType type, AIProviderApiKey key)
    {
        if (string.IsNullOrWhiteSpace(key.Value))
        {
            return type == AIProviderType.OpenAICompatible ? "Keyless" : "Invalid";
        }

        return type switch
        {
            AIProviderType.Anthropic when AnthropicCredential.IsOAuthToken(key) => "Subscription",
            AIProviderType.OpenAI or AIProviderType.OpenAICodex => OpenAIKind(type, key),
            _ => "ApiKey"
        };
    }

    static string OpenAIKind(AIProviderType type, AIProviderApiKey key) =>
        OpenAICredential.IsUsableSubscriptionCredential(key) ? "Subscription" :
        type == AIProviderType.OpenAICodex || OpenAICredential.IsSubscriptionCredential(key) ? "Invalid" : "ApiKey";

    static string Target(AIProviderType type, AIProviderEndpoint endpoint, AIProviderApiKey key) => type switch
    {
        AIProviderType.OpenAI or AIProviderType.OpenAICodex when Kind(type, key) == "Subscription" => "https://chatgpt.com",
        AIProviderType.OpenAI => "https://api.openai.com",
        AIProviderType.Anthropic => AnthropicOrigin,
        AIProviderType.ZAI when string.IsNullOrWhiteSpace(endpoint.Value) => ZAIProviderClient.DefaultEndpoint,
        AIProviderType.AzureOpenAI or AIProviderType.OpenAICompatible or AIProviderType.ZAI => endpoint.Value,
        _ => string.Empty
    };

    static string UsageTarget(AIProviderType type) => type switch
    {
        AIProviderType.Anthropic => AnthropicOrigin,
        AIProviderType.OpenAI => "https://api.openai.com",
        _ => string.Empty
    };
}

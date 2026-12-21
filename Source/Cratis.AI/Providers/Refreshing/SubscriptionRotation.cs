// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Adding;
using Cratis.AI.Providers.Codex;
using Cratis.AI.Providers.Configuring;
using Cratis.AI.Providers.Reconfiguring;
using Cratis.AI.Providers.SigningIn;
using Cratis.Arc.Tenancy;
using Cratis.Chronicle;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Cratis.AI.Providers.Refreshing;

/// <summary>
/// Records rotations against the credential that was actually exchanged, with an encrypted write-ahead
/// record that can be retried after a failed publication or a restart.
/// </summary>
/// <param name="client">Resolves the Chronicle store for each operation.</param>
/// <param name="options">The configured Chronicle store name.</param>
/// <param name="tenants">Resolves tenant scope from server context.</param>
internal sealed class SubscriptionRotation(IChronicleClient client, IOptions<ChronicleClientOptions> options, ITenantIdAccessor tenants)
{
    readonly IDataProtector _uncommitted = new EphemeralDataProtectionProvider().CreateProtector(nameof(SubscriptionRotation));
    readonly Dictionary<(SignInRecordingTarget Target, AIProviderId Provider), (EventSequenceNumber Revision, string Protected)> _pending = [];

    /// <summary>Reloads the current credential and its revision under the caller's refresh gate.</summary>
    /// <param name="provider">The provider to refresh.</param>
    /// <returns>The revision-bound operation, or null when no consistent credential is available.</returns>
    internal async Task<SubscriptionRotationAttempt?> Load(AIProviderId provider)
    {
        var target = new SignInRecordingTarget(options.Value.EventStore, tenants.Current);
        var store = await target.GetEventStore(client);
        EventSourceId source = provider;
        var types = ProviderCredentialEvents.TypesIn(store);
        var revision = await store.EventLog.GetTailSequenceNumber(source, filterEventTypes: types);
        if (!revision.IsActualValue)
        {
            return null;
        }

        var key = (target, provider);
        var uncommitted = ReadPending(key, revision);
        var current = await ReloadAtRevision(store, source, types, revision);
        return current is null ? null : new(store, provider, types, revision, current, uncommitted, replacement => Remember(key, revision, replacement));
    }

    static async Task<ConfiguredAIProvider?> ReloadAtRevision(IEventStore store, EventSourceId source, EventType[] types, EventSequenceNumber revision)
    {
        var events = await store.EventLog.GetFromSequenceNumber(revision, source, types);
        if (events.Count != 1 || events[0].Context.SequenceNumber != revision)
        {
            return null;
        }

        var credential = events[0].Content switch
        {
            OpenAIProviderAdded added => added.ApiKey,
            OpenAIProviderReconfigured reconfigured => reconfigured.ApiKey,
            OpenAIModelConfigured configured => configured.ApiKey,
            OpenAICodexProviderAdded added => added.ApiKey,
            OpenAISubscriptionCredentialRefreshed refreshed => refreshed.ApiKey,
            AnthropicProviderAdded added => added.ApiKey,
            AnthropicProviderReconfigured reconfigured => reconfigured.ApiKey,
            AnthropicModelConfigured configured => configured.ApiKey,
            ClaudeSubscriptionCredentialRefreshed refreshed => refreshed.ApiKey,
            ClaudeSubscriptionSignedIn signedIn => signedIn.ApiKey,
            _ => AIProviderApiKey.NotSet
        };
        if (credential == AIProviderApiKey.NotSet)
        {
            return null;
        }

        // Refuse to exchange an old projection value under a newer event revision.
        var current = await store.ReadModels.GetInstanceById<ConfiguredAIProvider>(source);
        var tail = await store.EventLog.GetTailSequenceNumber(source, filterEventTypes: types);
        return current?.ApiKey == credential && tail == revision ? current : null;
    }

    AIProviderApiKey? ReadPending((SignInRecordingTarget Target, AIProviderId Provider) key, EventSequenceNumber revision)
    {
        if (!_pending.TryGetValue(key, out var pending))
        {
            return null;
        }

        if (pending.Revision == revision)
        {
            return new(_uncommitted.Unprotect(pending.Protected));
        }

        _pending.Remove(key);
        return null;
    }

    void Remember((SignInRecordingTarget Target, AIProviderId Provider) key, EventSequenceNumber revision, AIProviderApiKey? replacement)
    {
        if (replacement is null)
        {
            _pending.Remove(key);
        }
        else
        {
            _pending[key] = (revision, _uncommitted.Protect(replacement.Value));
        }
    }
}

/// <summary>
/// One snapshot of the provider under the refresh gate. Neither staging nor publishing can overwrite
/// a provider credential modified after this snapshot.
/// </summary>
/// <param name="store">The captured event store and namespace.</param>
/// <param name="provider">The provider stream.</param>
/// <param name="types">The event types included in the credential revision.</param>
/// <param name="revision">The revision of the credential being spent.</param>
/// <param name="current">The provider state at that revision.</param>
/// <param name="uncommitted">The replacement held in encrypted memory if staging previously failed.</param>
/// <param name="remember">Protects or clears the replacement held in memory.</param>
internal sealed class SubscriptionRotationAttempt(
    IEventStore store,
    AIProviderId provider,
    EventType[] types,
    EventSequenceNumber revision,
    ConfiguredAIProvider? current,
    AIProviderApiKey? uncommitted,
    Action<AIProviderApiKey?> remember)
{
    /// <summary>Gets the current credential from the revision-bound snapshot.</summary>
    internal AIProviderApiKey? Current => current?.ApiKey;

    /// <summary>Gets the vendor of the provider the snapshot was read from.</summary>
    internal AIProviderType? Type => current?.Type;

    /// <summary>Finds a previously exchanged replacement for this revision.</summary>
    /// <returns>The replacement if one is pending publication.</returns>
    internal async Task<AIProviderApiKey?> Recover()
    {
        var stagedType = store.EventTypes.GetEventTypeFor(typeof(OpenAISubscriptionReplacementStaged));
        var staged = await store.EventLog.GetFromSequenceNumber(revision.Next(), provider, [stagedType]);
        return FindStaged(staged)?.Credential ?? uncommitted;
    }

    /// <summary>Stages the replacement and publishes it if the pre-exchange revision still matches.</summary>
    /// <param name="replacement">The result of the exchange, or its recovered value.</param>
    /// <returns>Whether the replacement became the provider's active credential.</returns>
    internal async Task<bool> Record(AIProviderApiKey replacement)
    {
        // Keep an encrypted copy even when Chronicle cannot accept the write-ahead record yet.
        remember(replacement);
        var stagedType = store.EventTypes.GetEventTypeFor(typeof(OpenAISubscriptionReplacementStaged));
        var stageTypes = types.Append(stagedType).ToArray();
        var staged = await store.EventLog.GetFromSequenceNumber(revision.Next(), provider, [stagedType]);
        if (FindStaged(staged)?.Credential != replacement)
        {
            // Include staging in the scope so only one successor can be staged for this revision.
            var stageScope = ProviderCredentialEvents.At(provider, revision, stageTypes);
            var stagedResult = await store.EventLog.Append(provider, new OpenAISubscriptionReplacementStaged(revision.Value, replacement), concurrencyScope: stageScope);
            if (!stagedResult.IsSuccess)
            {
                return false;
            }
        }

        var recording = current?.Type == AIProviderType.Anthropic
            ? new RecordRefreshedClaudeSubscription(provider, replacement).Decide(current)
            : new RecordRefreshedOpenAISubscription(provider, replacement).Handle(current);
        if (!recording.TryGetResult(out var events))
        {
            return false;
        }

        var result = await store.EventLog.AppendMany(provider, events, concurrencyScope: ProviderCredentialEvents.At(provider, revision, types));
        if (result.IsSuccess)
        {
            remember(null);
        }

        return result.IsSuccess;
    }

    OpenAISubscriptionReplacementStaged? FindStaged(IEnumerable<AppendedEvent> events) =>
        events.Select(item => item.Content).OfType<OpenAISubscriptionReplacementStaged>().FirstOrDefault(item => item.ExpectedRevision == revision.Value);
}

/// <summary>
/// A replacement token that must survive publication failure. Chronicle protects the credential at rest.
/// </summary>
/// <remarks>
/// Internal write-ahead bookkeeping, not part of the consumer contract. Consumers must react to
/// <see cref="OpenAISubscriptionCredentialRefreshed"/> only, which is the sole signal of a credential change.
/// That event does not always follow this one: the staged replacement stays unpublished when the provider is
/// no longer configured, when the credential revision has moved, or when the process stops between the two appends.
/// </remarks>
/// <param name="ExpectedRevision">The credential revision consumed by the exchange.</param>
/// <param name="Credential">The encrypted replacement credential.</param>
[EventType]
internal sealed record OpenAISubscriptionReplacementStaged(ulong ExpectedRevision, AIProviderApiKey Credential);

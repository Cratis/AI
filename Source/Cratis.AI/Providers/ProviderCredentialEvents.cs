// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Adding;
using Cratis.AI.Providers.Codex;
using Cratis.AI.Providers.Configuring;
using Cratis.AI.Providers.Copilot;
using Cratis.AI.Providers.Reconfiguring;
using Cratis.AI.Providers.Refreshing;
using Cratis.AI.Providers.Removing;
using Cratis.AI.Providers.SigningIn;
using Cratis.Chronicle;
using Cratis.Chronicle.EventSequences.Concurrency;

namespace Cratis.AI.Providers;

/// <summary>
/// The event types that change a provider's credential or end its lifetime. Revisions count writes,
/// not comparisons of secret values: a disconnect or a reconfiguration to the same value still wins.
/// </summary>
internal static class ProviderCredentialEvents
{
    static readonly Type[] _types =
    [
        typeof(OpenAIProviderAdded), typeof(OpenAIProviderReconfigured), typeof(OpenAIModelConfigured),
        typeof(OpenAICodexProviderAdded), typeof(OpenAICodexProviderDisconnected), typeof(OpenAISubscriptionCredentialRefreshed), typeof(ClaudeSubscriptionCredentialRefreshed), typeof(ClaudeSubscriptionSignedIn),
        typeof(CopilotProviderAdded), typeof(CopilotProviderConnected), typeof(CopilotProviderDisconnected),
        typeof(AnthropicProviderAdded), typeof(ClaudeSubscriptionProviderAdded), typeof(AnthropicProviderReconfigured), typeof(AnthropicModelConfigured),
        typeof(AzureOpenAIProviderAdded), typeof(AzureOpenAIProviderReconfigured), typeof(AzureOpenAIModelConfigured),
        typeof(OpenAICompatibleProviderAdded), typeof(OpenAICompatibleProviderReconfigured), typeof(OpenAICompatibleModelConfigured),
        typeof(ZAIProviderAdded), typeof(ZAIProviderReconfigured), typeof(AIProviderRemoved), typeof(AIModelRemoved)
    ];

    /// <summary>Resolves the credential event types registered in the given store.</summary>
    /// <param name="store">The store where the provider is configured.</param>
    /// <returns>The types used to narrow reads and optimistic writes.</returns>
    internal static EventType[] TypesIn(IEventStore store) => _types.Select(store.EventTypes.GetEventTypeFor).ToArray();

    /// <summary>Checks whether an event changes the credential revision.</summary>
    /// <param name="event">The appended event.</param>
    /// <returns>Whether it changes the revision.</returns>
    internal static bool ChangesCredential(AppendedEvent @event) => _types.Contains(@event.Content.GetType());

    /// <summary>Requires the given revision to still be the tail of the specified provider events.</summary>
    /// <param name="source">The provider stream.</param>
    /// <param name="revision">The expected last matching event, if any.</param>
    /// <param name="types">The event types that participate in the check.</param>
    /// <returns>The scope to use on the append.</returns>
    internal static ConcurrencyScope At(EventSourceId source, EventSequenceNumber revision, IEnumerable<EventType> types) =>
        new(revision.IsActualValue ? revision : EventSequenceNumber.BeforeFirst, source, EventStreamType.All, EventStreamId.Default, EventSourceType.Default, types);
}

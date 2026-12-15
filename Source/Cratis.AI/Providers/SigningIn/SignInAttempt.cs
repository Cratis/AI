// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.AI.Providers.Configuring;
using Cratis.AI.Providers.Copilot;
using Cratis.AI.Providers.Removing;
using Cratis.Chronicle;
using Cratis.Chronicle.EventSequences.Concurrency;
using Cratis.Execution;

namespace Cratis.AI.Providers.SigningIn;

/// <summary>
/// The credential revision observed before a device flow and the committed start that owns its outcome.
/// </summary>
/// <param name="store">The event store and namespace captured when the flow began.</param>
/// <param name="source">The provider stream.</param>
/// <param name="opening">The pre-flow credential revision and start identity bounds.</param>
/// <param name="started">The event returned to the start command.</param>
/// <param name="completed">The terminal event for success.</param>
/// <param name="failed">Creates a terminal failure event for the current pending sign-in.</param>
internal sealed class SignInAttempt(IEventStore store, EventSourceId source, SignInOpening opening, object started, object completed, Func<string, object> failed)
{
    const string Superseded = "The sign-in was superseded. Start another one if needed.";
    const string RecordingFailed = "The sign-in could not be completed. Start another one.";

    readonly Type[] _statusTypes = [started.GetType(), completed.GetType(), failed(string.Empty).GetType()];
    AppendedEvent? _start;

    /// <summary>Waits for this attempt's own start to commit before polling the provider.</summary>
    /// <param name="expiresAt">The expiry of the device flow.</param>
    /// <returns>Whether the start was found.</returns>
    internal async Task<bool> WaitForStart(DateTimeOffset expiresAt)
    {
        var commitDeadline = DateTimeOffset.UtcNow.AddSeconds(30);
        var deadline = expiresAt > commitDeadline ? expiresAt : commitDeadline;
        var types = new[] { store.EventTypes.GetEventTypeFor(started.GetType()) };
        do
        {
            var events = await store.EventLog.GetFromSequenceNumber(opening.FirstPossibleStart, source, types);
            _start = events.FirstOrDefault(item => MatchesStart(item.Content) &&
                (opening.Correlation is null || item.Context.CorrelationId == opening.Correlation));
            if (_start is not null)
            {
                return true;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }
        while (DateTimeOffset.UtcNow < deadline);

        return false;
    }

    /// <summary>Commits the credential and completion together, provided this attempt still owns both.</summary>
    /// <param name="decide">Decides whether the current provider can accept the credential.</param>
    /// <returns>Whether completion committed.</returns>
    internal async Task<bool> Complete(Func<ConfiguredAIProvider?, IEnumerable<object>?> decide)
    {
        var snapshot = await Read();
        if (!snapshot.IsCurrent(_start) || snapshot.CredentialRevision != opening.CredentialRevision)
        {
            await Fail(Superseded);
            return false;
        }

        var current = snapshot.Removed ? null : await store.ReadModels.GetInstanceById<ConfiguredAIProvider>(source);
        if (decide(current) is { } events)
        {
            var scope = ProviderCredentialEvents.At(source, snapshot.Revision, snapshot.Types);
            if (await TryAppendCompletion(events, scope))
            {
                return true;
            }
        }

        await Fail(RecordingFailed);
        return false;
    }

    /// <summary>Ends this attempt without modifying the credential or ending a subsequent attempt.</summary>
    /// <param name="reason">A non-secret, user-facing failure reason.</param>
    /// <returns>Awaitable task.</returns>
    internal async Task Fail(string reason)
    {
        if (_start is null)
        {
            return;
        }

        // A concurrent start or end can win the status append. Re-read so that we either
        // end our own pending sign-in or record supersession without clearing the newer row.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var snapshot = await Read();
            var startRevision = _start.Context.SequenceNumber;
            if (snapshot.History.HasEnded(startRevision))
            {
                return;
            }

            var outcome = snapshot.IsCurrent(_start)
                ? failed(snapshot.CredentialRevision == opening.CredentialRevision ? reason : Superseded)
                : new ProviderDeviceSignInSuperseded(startRevision.Value);
            var scope = ProviderCredentialEvents.At(source, snapshot.Revision, snapshot.Types);
            var result = await store.EventLog.Append(source, outcome, concurrencyScope: scope);
            if (result.IsSuccess)
            {
                return;
            }
        }
    }

    // Storage can reduce the precision of ExpiresAt; the provider's user code identifies the start.
    bool MatchesStart(object persisted) =>
        persisted.GetType() == started.GetType() && (started, persisted) switch
        {
            (OpenAISubscriptionSignInStarted expected, OpenAISubscriptionSignInStarted actual) => expected.UserCode == actual.UserCode,
            (CopilotSignInStarted expected, CopilotSignInStarted actual) => expected.UserCode == actual.UserCode,
            _ => false
        };

    async Task<bool> TryAppendCompletion(IEnumerable<object> events, ConcurrencyScope scope)
    {
        try
        {
            var result = await store.EventLog.AppendMany(source, [.. events, completed], concurrencyScope: scope);
            return result.IsSuccess;
        }
        catch (Exception)
        {
            // Do not log an exception from the credential-bearing append. Fail rechecks the log, so
            // a failed response after a committed append does not create a second terminal event.
            return false;
        }
    }

    async Task<Snapshot> Read()
    {
        var types = ProviderCredentialEvents.TypesIn(store)
            .Concat(_statusTypes.Append(typeof(ProviderDeviceSignInSuperseded)).Select(store.EventTypes.GetEventTypeFor)).ToArray();
        var events = await store.EventLog.GetForEventSourceIdAndEventTypes(source, types);
        var credential = events.LastOrDefault(ProviderCredentialEvents.ChangesCredential);
        var history = new AttemptHistory(
            events.Where(item => _statusTypes.Contains(item.Content.GetType())).ToArray(),
            events.Select(item => item.Content).OfType<ProviderDeviceSignInSuperseded>().ToArray(),
            started.GetType());
        return new Snapshot(types, events.Count == 0 ? EventSequenceNumber.Unavailable : events[^1].Context.SequenceNumber, credential, history);
    }

    sealed record Snapshot(EventType[] Types, EventSequenceNumber Revision, AppendedEvent? Credential, AttemptHistory History)
    {
        internal EventSequenceNumber CredentialRevision => Credential?.Context.SequenceNumber ?? EventSequenceNumber.Unavailable;
        internal bool Removed => Credential?.Content is AIProviderRemoved or AIModelRemoved;
        internal bool IsCurrent(AppendedEvent? start) => start is not null && History.Statuses.LastOrDefault()?.Context.SequenceNumber == start.Context.SequenceNumber;
    }

    sealed record AttemptHistory(AppendedEvent[] Statuses, ProviderDeviceSignInSuperseded[] Supersessions, Type StartedType)
    {
        internal bool HasEnded(EventSequenceNumber start) =>
            Supersessions.Any(item => item.Attempt == start.Value) ||
            (Statuses.FirstOrDefault(item => item.Context.SequenceNumber.Value > start.Value) is { } next && next.Content.GetType() != StartedType);
    }
}

/// <summary>
/// The pre-flow credential revision and the lower bound of the start event's identity.
/// </summary>
/// <param name="CredentialRevision">The last credential event observed before starting.</param>
/// <param name="FirstPossibleStart">The earliest sequence number the start could have.</param>
/// <param name="Correlation">The start command's correlation, if executing in a unit of work.</param>
internal sealed record SignInOpening(EventSequenceNumber CredentialRevision, EventSequenceNumber FirstPossibleStart, CorrelationId? Correlation)
{
    /// <summary>Captures the attempt's starting state before initiating the provider flow.</summary>
    /// <param name="store">The server-selected store and namespace.</param>
    /// <param name="source">The provider stream.</param>
    /// <returns>The revision and start identity information.</returns>
    internal static async Task<SignInOpening> Capture(IEventStore store, EventSourceId source)
    {
        var firstPossibleStart = await store.EventLog.GetNextSequenceNumber();
        var revision = await store.EventLog.GetTailSequenceNumber(source, filterEventTypes: ProviderCredentialEvents.TypesIn(store));
        var unit = store.UnitOfWorkManager;
        return new(revision, firstPossibleStart, unit.HasCurrent ? unit.Current.CorrelationId : null);
    }
}

/// <summary>
/// A pending device flow was replaced by a newer start. It must not remove the newer pending row.
/// </summary>
/// <remarks>
/// Internal sign-in bookkeeping, not part of the consumer contract. It says nothing about provider authority;
/// consumers deciding whether a credential changed react to the credential-refreshed event only.
/// </remarks>
/// <param name="Attempt">Sequence number of the replaced start.</param>
[EventType]
internal sealed record ProviderDeviceSignInSuperseded(ulong Attempt);

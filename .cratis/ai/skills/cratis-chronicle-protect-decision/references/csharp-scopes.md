# Attach the predicate used by an explicit decision

## Contents

- Build the scope from the position the decision used
- Read the result
- Inspect a scope and a position
- Refusals before sending
- Derive a scope only for writes without an earlier decision

## Build the scope from the position the decision used

Prefer the decision token: it captures both the fold's position and its filters. When you own a different, equally consistent read, import `Cratis.Chronicle.EventSequences.Concurrency` and build its predicate. Here `observed` is the position used by that read, **not** a tail fetched after deciding.

```csharp
var watched = new[] { typeof(SeatOffered).GetEventType()!, typeof(SeatReserved).GetEventType()! };
var observed = await eventStore.EventLog.GetTailSequenceNumber(eventSourceId: source, filterEventTypes: watched);
if (observed.IsUnavailable) return; // No seats offered.
var history = await eventStore.EventLog.GetForEventSourceIdAndEventTypes(source, watched);
var available = 0;
foreach (var e in history)
{
    if (e.Context.SequenceNumber.Value > observed.Value) continue;
    available += e.Content switch { SeatOffered => 1, SeatReserved => -1, _ => throw new System.InvalidOperationException() };
}
if (available <= 0) return;
var scope = new ConcurrencyScopeBuilder().WithEventSourceId(source).WithEventTypes(watched).WithSequenceNumber(observed).Build();
var result = await eventStore.EventLog.Append(source, new SeatReserved(), concurrencyScope: scope);
```

Import `Cratis.Chronicle.Events` for `GetEventType()`.

- `WithSequenceNumber` bounds matching history from above. For an empty matching history use `.ExpectingNoMatchingEvent()` instead. Zero is an actual position. `ConcurrencyScope.None` disables the check for a deliberately unconditional append; `NotSet` means no explicit scope supplied.
- Add `.WithEventSourceType(sourceType)`, `.WithEventStreamType(streamType)` or `.WithEventStreamId(streamId)` only for dimensions that bounded the read; omitting a dimension broadens the predicate. `ForEventSource<Trip>(stream: "Departures", streamId: streamId)` uses an `IEventSource` definition to set source type and resolve the declared stream, **not** the source ID.
- `WithEventType(typeof(SeatReserved))` and `WithEventType(eventType)` accept runtime types and Chronicle event types; `WithEventTypes(watched)` adds a collection. Without a type restriction all matching types count. Never omit a type that can change the rule.
- For several operations on one source, import `Cratis.Chronicle.EventSequences.Operations` and use `await eventStore.EventLog.ForEventSourceId(source, s => s.WithConcurrencyScope(scope).Append(new SeatReserved())).Perform();`. The configuration overload, e.g. `WithConcurrencyScope(b => b.WithEventSourceId(source).ExpectingNoMatchingEvent())`, builds the scope inline.
- For a mixed batch use `await eventStore.EventLog.AppendMany(events, concurrencyScopes: new Dictionary<EventSourceId, ConcurrencyScope> { [source] = scope, [other] = otherScope });`. Match the label to the scope's explicit source ID. An independent guard (a label without appended events) must identify its own protected history explicitly. For multiple predicates under one label pass the ordered `IEnumerable<KeyValuePair<EventSourceId, ConcurrencyScope>>` overload with `correlationId` and `tags`. With no explicit scope for a label, the client resolves each distinct route (declared dimensions, stream type, stream ID and source type) through the strategy. A route can resolve to no checked guard, for example an empty matching history under default settings. Equal resolved predicates share the earliest expected position, even when they come from different routes; different predicates keep separate guards, and the client never widens them into a whole-source check. In a batch without idempotency keys, several guards under one label, derived or explicit, need a kernel that advertises scope conjunctions. Otherwise the client throws `IncompatibleConcurrencyScopesForEventSource` before sending, and nothing is appended. Upgrade the kernel, or deliberately pass one explicit scope that covers the whole decision and accept broader conflicts. A batch in which any event carries an idempotency key refuses several distinct guards under one label even on a capable kernel, and writes nothing. It also checks only labels that still have new events to write, so it drops independent guards and guards on labels whose events were already appended. Do not use idempotency keys when the decision depends on such a guard. Do not split the batch: separate appends no longer protect the decision atomically. Do not overwrite a guard in a dictionary. Inspect `AppendManyResult.ConcurrencyViolations` (single append: `AppendResult.ConcurrencyViolation`) separately from constraint violations and unknown outcomes.

## Read the result

Check `HasConcurrencyViolations` on every append. A single append exposes `ConcurrencyViolation`; a batch exposes `ConcurrencyViolations`.

- A `ConcurrencyViolation` carries `EventSourceId`, `ExpectedEventSequenceNumber` and `ActualEventSequenceNumber`. When the kernel reports them it also carries `ConflictingEventTypeId` and `ConflictingEventSequenceNumber` (the first matching event after the expected position; both stay empty when that event could not be looked up), `Scope` (the predicate and expected position that failed) and `ScopeIndex`. All four are optional diagnostics and can be absent; a single-scope append can omit `Scope` and `ScopeIndex`. `ScopeIndex` counts the scopes the client sent after merging duplicates and resolving derived ones, not the list you passed: identify the failed guard by `Scope`. A violation caused by revised or redacted history rather than by a new event has equal expected and actual positions and no conflicting event. Log the violation, then read again and make a new decision; never resend the stale events.
- `ConcurrencyCheckPerformed` on a single append is true only when its scope was actually compared against the event store. It is false for `ConcurrencyScope.None`, when no scope was supplied or resolved, for an unchecked first append into a scope, and for an incomplete scope that was skipped. A success with false proves nothing about contention. Assert true in contention tests and whenever correctness depends on the guard running.
- On a batch the flag is true only when every scope sent was checked. False can therefore mean that some scopes were checked and others skipped: make every scope checkable rather than reading false as "nothing ran". A batch carrying idempotency keys is different. It first drops the guards on read-only labels and on labels already appended. It then reports true when, on any append attempt it made, every remaining scope was checkable; one unchecked remaining scope keeps that attempt false. An attempt that failed its check and wrote nothing still counts. True there proves neither that events were written nor that every dependency was checked.

## Inspect a scope and a position

- `scope.ExpectsNoMatchingEvent` is true when the scope asserts absence, which is what `.ExpectingNoMatchingEvent()` builds.
- `scope.IsIncomplete` is true when the scope is neither `NotSet` nor `None` and carries neither a position nor an absence expectation. An incomplete explicit scope that narrows history is treated as expecting absence unless `SkipIncompleteExplicitScopes` is on; one with no narrowing at all is sent unchecked.
- `EventSequenceNumber.First` is position zero, a real position. A tail lookup over empty matching history returns `EventSequenceNumber.Unavailable` (`IsUnavailable`); `IsActualValue` is true only for a real position. Express absence with `.ExpectingNoMatchingEvent()`, never with `First` or `Unavailable`.

## Refusals before sending

The client throws these while building or validating the append. Nothing is sent and nothing is appended. Fix the scope; do not drop a guard to make the append pass.

| Exception | Cause | Fix |
| --- | --- | --- |
| `ConcurrencyScopeLabelMustBeSpecified` | An event target or a scope label is unspecified, empty or whitespace | Give every event and every scope a real source ID |
| `ConcurrencyScopeEventSourceIdDoesNotMatchLabel` | A scope narrows by a source ID other than the label it is passed under | Label the scope with the source ID it narrows by |
| `IndependentConcurrencyScopeMustBeExplicit` | A label without appended events has a scope that is `NotSet` or incomplete | Give that scope a position or `.ExpectingNoMatchingEvent()` |
| `DuplicateConcurrencyScopeForEventSourceId` | One label carries contradictory scopes: the same predicate with two different positions, or `None` or `NotSet` mixed with another scope | Keep one scope per predicate; do not mix unchecked and checked scopes under a label |
| `IncompatibleConcurrencyScopesForEventSource` | Several distinct guards under one label on a kernel that does not advertise scope conjunctions | Upgrade the kernel, or pass one explicit scope that covers the whole decision; do not split the batch |
| `ConcurrencyScopeStreamDoesNotMatchAppend` | A definition-linked scope (`ForEventSource<T>(stream: ...)`) names another stream of the same definition than the single append is routed to | Guard the append's own stream. To guard another stream of the same source as well, use the ordered `AppendMany` overload and pass that stream's scope under the append's source label, not under a separate label. Pass the write-side scope explicitly beside it: an explicit scope for a label replaces the derived one |

## Derive a scope only for writes without an earlier decision

`ConcurrencyOptions.DefaultStrategy` defaults to `typeof(OptimisticConcurrencyStrategy)`. The strategy's `GetScope(source, eventTypes: watched)` reads the tail with the same filters it puts on the predicate. Its `GetScope(dimensions, source, ...)` overload applies the definition's concurrency dimensions, so a guard need not be per source. `[EventStream("Stream", Concurrency = ConcurrencyDimensions.EventSourceId | ConcurrencyDimensions.EventStreamType | ConcurrencyDimensions.EventStreamId)]` replaces the `[EventSource(..., Concurrency = ...)]` dimensions for appends through that stream; include `EventSourceId` when the rule is per instance. A strategy evaluated at append time cannot protect an earlier read.

- Set `options.ConcurrencyOptions.CheckFirstAppendIntoAScope = true` to have the optimistic strategy expect absence on an empty filtered tail. By default it skips the first check. Do not design on an unchecked first append: turn the option on, or pass `ConcurrencyScope.None` where an unchecked write is intended. An explicit absence expectation does not depend on this option.
- For a custom strategy set `DefaultStrategy = typeof(MyStrategy)` implementing `IConcurrencyScopeStrategy` (assigning any other type throws `TypeIsNotAConcurrencyStrategy` at configuration); do not substitute custom strategy guards for enforced read protection. Return `ConcurrencyScope.None` only when an unchecked write is intended.
- Keep `SkipIncompleteExplicitScopes` false: a narrowed explicit scope missing a position otherwise becomes unchecked rather than expecting absence. Keep `AllowRouteScopeStreamMismatch` false: a definition-linked explicit scope must match a single append's stream. Instead of weakening route validation, pass a dependency on another source as a labelled independent condition, and one on another stream of the same source under that source's label in the ordered batch overload.

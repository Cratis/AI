# Attach the predicate used by an explicit decision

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
- For a mixed batch use `await eventStore.EventLog.AppendMany(events, concurrencyScopes: new Dictionary<EventSourceId, ConcurrencyScope> { [source] = scope, [other] = otherScope });`. Match the label to the scope's explicit source ID. An independent guard (a label without appended events) must identify its own protected history explicitly. For multiple predicates under one label pass the ordered `IEnumerable<KeyValuePair<EventSourceId, ConcurrencyScope>>` overload with `correlationId` and `tags`. Repeated labels need a kernel that advertises scope conjunctions; otherwise the append throws `IncompatibleConcurrencyScopesForEventSource`. Do not overwrite a guard in a dictionary. Inspect `AppendManyResult.ConcurrencyViolations` (single append: `AppendResult.ConcurrencyViolation`) separately from constraint violations and unknown outcomes.

## Derive a scope only for writes without an earlier decision

`ConcurrencyOptions.DefaultStrategy` defaults to `typeof(OptimisticConcurrencyStrategy)`. The strategy's `GetScope(source, eventTypes: watched)` reads the tail with the same filters it puts on the predicate. Its `GetScope(dimensions, source, ...)` overload applies the definition's concurrency dimensions, so a guard need not be per source. `[EventStream("Stream", Concurrency = ConcurrencyDimensions.EventSourceId | ConcurrencyDimensions.EventStreamType | ConcurrencyDimensions.EventStreamId)]` replaces the `[EventSource(..., Concurrency = ...)]` dimensions for appends through that stream; include `EventSourceId` when the rule is per instance. A strategy evaluated at append time cannot protect an earlier read.

- Set `options.ConcurrencyOptions.CheckFirstAppendIntoAScope = true` to have the optimistic strategy expect absence on an empty filtered tail. By default it skips the first check. An explicit absence expectation does not depend on this option.
- For a custom strategy set `DefaultStrategy = typeof(MyStrategy)` implementing `IConcurrencyScopeStrategy`; do not substitute custom strategy guards for enforced read protection. Return `ConcurrencyScope.None` only when an unchecked write is intended.
- Keep `SkipIncompleteExplicitScopes` false: a narrowed explicit scope missing a position otherwise becomes unchecked rather than expecting absence. Keep `AllowRouteScopeStreamMismatch` false: a definition-linked explicit scope must match a single append's stream. Use a labelled independent condition for a separate dependency instead of weakening route validation.

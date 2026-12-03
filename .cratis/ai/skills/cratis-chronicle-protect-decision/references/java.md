# Guard the Java append with the history actually read

## Contents

- One bay, two events that determine occupancy
- Select only dimensions the decision actually used
- Share a guard or check several sources atomically
- Routing-derived guards are for writes without earlier decision evidence
- Not supported in this SDK

Use the Chronicle JVM client with a connected `EventStore` in the intended namespace. Register the `@EventType` classes before reading or appending. Use the blocking facade from `io.cratis.chronicle.java` in the command owner. It does not turn a read-model lookup into a protected read. `BlockingEventStore.getEventLog()` already returns a `BlockingEventSequence`; wrap only a suspending store's log yourself. The static bridges below take the suspending sequence, so pass `log.unwrap()` when you hold the blocking one.

## One bay, two events that determine occupancy

Here `BayAssigned` and `BayReleased` use their simple class names as registered IDs. Every occupancy change for the bay must use its ID as event source. Read the complete matching history, not the current projection followed by a tail query. In this rule the last occupancy change alone determines whether the bay is free.

```java
import io.cratis.chronicle.eventSequences.AppendedEvent;
import io.cratis.chronicle.eventSequences.concurrency.ConcurrencyScopeBuilder;
import io.cratis.chronicle.events.EventTypeDescriptor;
import io.cratis.chronicle.java.*;
import java.util.Comparator;
import java.util.List;

// Inside the command, with store, bayId and the proposed assignment in scope:
var log = new BlockingEventSequence(store.getEventLog());
var assigned = EventTypeDescriptor.parse("BayAssigned");
var released = EventTypeDescriptor.parse("BayReleased");
var releasedId = "BayReleased+"; // toString() is id+generation
var history = log.getForEventSourceIdAndEventTypes(bayId, BayAssigned.class, BayReleased.class);
var last = history.stream().max(Comparator.comparingLong(
    (AppendedEvent e) -> e.getContext().getSequenceNumber()));
if (last.isPresent() && !last.get().getContext().getEventType().toString().startsWith(releasedId)) {
    throw new IllegalStateException("Bay occupied"); // business refusal, not a race
}
var builder = new ConcurrencyScopeBuilder().withEventSourceId()
    .withEventTypes(List.of(assigned, released));
if (last.isEmpty()) builder.withExpectsNoMatchingEvent();
else ConcurrencyScopeBuilderJavaBridge.withSequenceNumber(builder, last.get().getContext().getSequenceNumber());
var scope = builder.build();
var options = new AppendOptionsBuilder().concurrencyScope(scope).build();
var result = log.append(bayId, assignment, options);
```

Compare the event type by ID: descriptor equality also compares generation and tombstone, and Java cannot reach the descriptor's inline ID accessor, so match the `id+` prefix of `toString()`. The bridge accepts a Java `long`; the underlying builder takes a Kotlin value class. A concrete position rejects *later matching* events; zero is an actual position. For a successful empty read assert absence instead; combining absence and an actual position is invalid. Do not treat a read error as empty. Report success only on `result.isSuccess()`. On `result.getConcurrencyViolation() != null`, inspect `getEventSourceId()` on the violation and re-decide from new history. Otherwise inspect `getConstraintViolations()` and `getErrors()`; reconcile an unknown transport outcome before retrying. In a two-writer check, interleave both reads before either append: only one assignment should be stored.

## Select only dimensions the decision actually used

`withEventSourceId()` selects the append's source ID, not a supplied ID. Without it the check is not source-local. Unset type/stream selectors and an empty type list do not restrict matching. `withEventType(assigned)` adds one descriptor; `withEventTypes(...)` adds several and `build()` removes duplicates. Include releases, not only assignments. Match registered IDs and generations (`EventTypeDescriptor.parse("BayAssigned+2")` when appropriate).

For a read confined to a classified source and concrete stream, add `builder.withEventSourceType("Depot").withEventStreamType("Shift").withEventStreamId(shiftId)` **only if** these are the dimensions of the history folded. Route writes consistently, e.g. `.eventSourceType("Depot").eventStreamType("Shift").eventStreamId(shiftId)` on the options builder. Guard filters do not route the write. `log.getTailSequenceNumber(bayId)` reads a source tail, not a boundary for an independently fetched view.

## Share a guard or check several sources atomically

For several events against one source, use `log.appendMany(bayId, events, options)`. Alternatively stage source-bound operations and let the owner perform them once:

```java
var ops = EventSequenceOperationsJavaBridge.operationsFor(store.getEventLog());
EventSequenceOperationsJavaBridge.forEventSourceId(ops, bayId, source -> {
    source.withConcurrencyScope(scope);
    EventSourceOperationsJavaBridge.append(source, assignment);
});
var results = EventSequenceOperationsJavaBridge.perform(ops);
```

For distinct sources, supply the guarded IDs as map keys, not as stream IDs (`EventForEventSourceId` is in `io.cratis.chronicle.eventSequences`):

```java
var results = EventSequenceJavaBridge.appendMany(store.getEventLog(),
    List.of(new EventForEventSourceId(oldBay, release), new EventForEventSourceId(newBay, assignment)),
    java.util.Map.of(oldBay, oldScope, newBay, newScope));
```

Use each decision's own scope; do not overwrite a second incompatible guard for the same ID. Inspect the results before acknowledging the batch. On rejection the SDK reports the first returned concurrency violation on each failed result, not a conflict per event.

## Routing-derived guards are for writes without earlier decision evidence

On a registered source declaration, `@EventSource(concurrency = {ConcurrencyDimension.EventSourceId})` selects source-local optimistic writes (`io.cratis.chronicle.eventSources`). Select `EventSourceType`, `EventStreamType` or `EventStreamId` for the corresponding routed dimensions. Route through the definition with `new AppendOptionsBuilder().throughEventSource(Depot.class, "Shift").build()` for its declared Shift stream. Nonempty stream concurrency dimensions replace the source defaults. With no effective dimensions there is no derived check. Otherwise the SDK looks up the selected tail at append time, asserting absence if empty. Distinct derived predicates for the same batch source are refused, not silently combined.

Omitting an explicit scope (or `ConcurrencyScope.Companion.getNotSet()`) leaves room for derivation. `ConcurrencyScope.Companion.getNone()` explicitly disables it; an empty builder also produces the unconstrained scope. Neither protects absence. An explicit scope wins over routing, so always supply the observed position or absence when the write follows a decision.

## Not supported in this SDK

- No decision-model admission, description, protected projection/reducer or per-stream model read, refusal diagnostics, detached token or participant enrollment. Read and guard complete event history yourself as above, or send the intent to an owner that can decide and commit it.
- No enforced validator/handler read injection, enrollment inspection, decision-read commit/rollback ownership, immediate-append refusal, validate-only completion, early HTTP owner feature or mapping conflicts back to model reads. Keep all writes together and inspect the actual nonempty guarded append before responding; ordinary transactions or display reads are not substitutes.
- No configurable default strategy, custom strategy hook or global first-append switch. Use explicit observed-position, expected-empty or deliberately unchecked scopes, or registered routing dimensions for append-time guards.

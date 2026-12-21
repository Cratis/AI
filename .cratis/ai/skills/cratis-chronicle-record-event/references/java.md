# Record a fact from Java

## Contents

- Declare and register
- Choose the route and guard
- Batches, staging and local notifications
- Payload value types
- Not supported in this SDK

Use the `io.cratis:chronicle` JVM client. The blocking facade and bridges are in `io.cratis.chronicle.java`; import sessions return futures. Names below are illustrative.

## Declare and register

```java
@EventType
public record ParcelWeighed(int grams) {}
```

Use `io.cratis.chronicle.events.EventType`; without an ID, the default, the simple class name is used. Pass `id = "..."` only to keep a stored ID stable across a class rename, to resolve a name collision, or to match an ID another system publishes. Generation defaults to 1; use e.g. `generation = 2` only with the corresponding migration. `@EventType(tombstone = true)` marks terminal meaning; it does not close a stream. Declare a linked correction with `@EventType @CompensationFor(eventType = ParcelWeighed.class) public record WeighingWithdrawn(String reason) {}`.

```java
var options = ChronicleOptions.fromConnectionString(connectionString).withArtifactsFrom("example.shipping");
try (var client = BlockingChronicleClient.connect(options)) {
    var store = client.getEventStore("shipping", namespace);
    store.awaitRegistration();
    var log = store.getEventLog();
    var accepted = log.append(parcelId, new ParcelWeighed(420));
    if (!accepted.isSuccess()) {
        handleRefusal(accepted.getConstraintViolations(), accepted.getConcurrencyViolation(), accepted.getErrors());
        return;
    }
    long position = accepted.getSequenceNumberValue();
}
```

Artifact discovery and registration are automatic by default. With `options.withoutAutoRegistration()`, call `store.registerAll()` yourself. `client.getEventStore("shipping")` selects the default namespace; `store.getEventSequence(sequenceId)` selects a non-log sequence. Keep the same string source ID across facts about that instance; the blocking facade also accepts `ConceptAs<String>` for single and single-source batch writes.

## Choose the route and guard

```java
@EventSource(name = "Parcel", description = "One tracked parcel",
    concurrency = {ConcurrencyDimension.EventSourceId, ConcurrencyDimension.EventStreamType},
    streams = {@EventStream(name = "Weighing", description = "Scale readings")})
class Parcel {}

var write = new AppendOptionsBuilder().throughEventSource(Parcel.class, "Weighing")
    .eventStreamId(scaleRunId).occurred(measuredAt).subject(subjectId)
    .tag("calibrated").correlationId(workflowId).causation(cause).build();
var result = log.append(parcelId, reading, write);
```

`EventStoreEventSources.getEventSources(store.unwrap()).getFor("Parcel")` looks up the registered definition; `getAll()` lists them. The declared route validates the stream and rejects conflicting explicit routing. Omit the stream name for the declared source alone. For a convention-owned route instead use `.eventSourceType("Parcel").eventStreamType("Weighing").eventStreamId(scaleRunId)`.

`occurred` takes a `java.time.Instant`; omit for normal recording time. `subject` defaults to the source ID, **not** a property of the event. Correlation is a UUID, not a deduplication key; identity comes from the current identity provider. `causation` accepts one cause or a list; `tag` and `tags(List<String>)` add plain strings. Entries of one batch that declare different causation chains throw `CausationDiffersAcrossBatch`: split the batch or leave causation unset.

Plain writes do not protect an earlier decision. For example, `var scope = ConcurrencyScopeBuilderJavaBridge.withSequenceNumber(new ConcurrencyScopeBuilder().withEventSourceId(), observedTail).build();` then pass `.concurrencyScope(scope)` on the builder. An explicit scope overrides the declared source dimensions. Re-decide on conflict (`cratis-chronicle-protect-decision`).

## Batches, staging and local notifications

```java
var same = log.appendMany(parcelId, List.of(reading, labelPrinted), write);
var entries = List.of(new EventForEventSourceId(parcelId, reading, "Weighing", scaleRunId),
                      new EventForEventSourceId(scaleId, scaleUsed));
var mixed = EventSequenceJavaBridge.appendMany(log.unwrap(), entries, Map.of(parcelId, scope), workflowId);
```

These are alternative atomic writes: check each returned `AppendResult`. Use `log.appendMany(entries)` without per-source guards or batch correlation. To accumulate before submitting:

```java
var ops = EventSequenceOperationsJavaBridge.operationsFor(log.unwrap());
ops.withCorrelationId(workflowId).withCausation(causes);
EventSequenceOperationsJavaBridge.forEventSourceId(ops, parcelId, source -> {
    EventSourceOperationsJavaBridge.append(source, reading, "Weighing", scaleRunId);
    EventSourceOperationsJavaBridge.withConcurrencyScope(source, b ->
        ConcurrencyScopeBuilderJavaBridge.withSequenceNumber(b.withEventSourceId(), observedTail));
});
var pending = ops.getEventsToAppend();
var results = EventSequenceOperationsJavaBridge.perform(ops);
```

`getAppendedEvents()` gives the pending payloads; `getEventsToAppend()` includes their routes. `clear()` resets the builder; `perform` does not clear it. For an owned transaction:

```java
try (var unit = store.beginUnitOfWork()) {
    store.getTransactional().append(parcelId, reading);
    store.getTransactional().appendMany(scaleId, scaleFacts);
    unit.commit();
    if (!unit.isSuccess()) handleFailure(unit.unwrap());
}
```

Closing an unfinished unit rolls back; `rollback()` explicitly discards. The current unit is tracked per thread: begin, stage, commit and close on the same thread, because `getTransactional()` called on another thread uses that thread's current unit, if it has one, and appends immediately when it has none. `commit()` appends in staging order, one atomic batch per run of consecutive events with the same sequence, source ID and options, one batch after another; a unit that stages for several sources (as above) is not atomic across them, and an earlier batch stays appended when a later one is rejected. One source alone is not enough: staging for it again after another source, or with different options, starts a new batch. When all-or-nothing matters, stage one unbroken run with the same sequence, source ID and options. Ordinary `log.append` is immediate. For local instrumentation `var job = EventLogJavaBridge.watchAppendOperations(store.unwrap().getEventLog(), this::recordMetrics);` receives lists of events with results; cancel with `job.cancel(null)`. Not a durable subscription.

See [history, import and seeding](java-history.md) for inspection, administration and bootstrap.

**Schedule a later fact:** `log.scheduleAppend(key, due, sourceId, event)` stores it until it is due; check `isScheduled()`. `appendManyWithSchedules`, `cancelScheduledAppend(key)`, `getScheduledAppend(key)` and `getScheduledAppends(...)` work as in Kotlin, and `ScheduledAppendsNotSupported` means the kernel lacks the capability (`getSupportsScheduledAppends()`).

## Payload value types

| Value | Stored as | Rule |
| --- | --- | --- |
| Enum | Its zero-based ordinal (a number) | Only add constants **at the end**; reordering or inserting changes the meaning of stored events. Names stored earlier are still read |
| `UUID`, `Instant`, `OffsetDateTime`, `ZonedDateTime`, `LocalDateTime`, `LocalDate`, `LocalTime`, `Duration`, `BigDecimal` | Typed values | Use these types, not strings, so sinks store typed values |
| `new Point(longitude, latitude)`, `new LineString(a, b, c)`, `new Polygon(new LinearRing(a, b, c, a))` from `io.cratis.fundamentals.geospatial` | GeoJSON | Longitude comes first. A hand-written coordinate class is stored as a plain object and is not indexed geospatially |
| A concept (`ConceptAs<T>`) | The wrapped value | Safe to adopt on an existing property; the stored shape does not change |
| A class with its own serializer that writes another shape | Whatever it writes | Declare `@JsonSchemaType(String.class)` (`io.cratis.chronicle.schemas`) with the written type, or values will not round-trip. Pointing it at the class itself throws `SelfReferencingJsonSchemaType` |

The same rules apply to read models and reducer state.

## Not supported in this SDK

- Event-member subject derivation on append: supply `subject` explicitly. Static tags, named pairs, scope/enricher and audience tagging: supply plain tags for classification; implement authorization separately. Payload information providers: construct the complete payload before append.
- Ordinary keyed append, prepared single/batch writes and server content verification: reconcile an uncertain write by reading the original history; do not blindly retry.
- Waiting for delivery on the result: check observer progress independently. The Spring starter's request filter (`cratis.chronicle.unit-of-work.enabled`, on by default) commits each request's unit after the handler returns unless it is already completed; when the response promises persistence, commit the current unit yourself before writing it.
- Revision, expected-tail closure, closure queries and manual reopening: append a correcting fact or use the owning administration service for closure management.
- Metadata-only, erased-property, paged/latest and route-filtered browsing: narrow by source/type where possible, inspect returned contexts, or use a purpose-built read model. Routed startup seed entries: use ordinary import if preserving original routes is essential.

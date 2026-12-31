# Fold a source's events in Java

## Contents

- Start and read
- Configure input and storage
- Batch instead of per-event handlers
- Operations and boundaries
- Definition errors
- Store reducer state in an external service

Use `io.cratis:chronicle`. The example names are illustrative. Put the public types below in separate files in the application's discovery package. `EventType` and `EventContext` are in `io.cratis.chronicle.events`, `ReadModel` and `Passive` in `io.cratis.chronicle.readModels`, and the handler annotations and batch types in `io.cratis.chronicle.observation`.

```java
@EventType(id = "slot-reserved")
public record SlotReserved(String reservation) {}

@EventType(id = "reservation-cancelled")
public record ReservationCancelled(String reservation) {}

@ReadModel(id = "slot-state")
public record SlotState(String id, String reservation) {}

@Reducer(id = "slot-occupancy")
public class SlotOccupancy {
    public SlotState reserve(SlotReserved event, SlotState state, EventContext context) {
        return new SlotState(context.getEventSourceId(), event.reservation());
    }

    public SlotState cancel(ReservationCancelled event, SlotState state) {
        if (state == null || !state.reservation().equals(event.reservation())) return state;
        return null; // Delete this source's model; the next reservation creates it again.
    }
}
```

Handlers are public instance methods discovered by the annotated **first parameter**, not the name. Return the actual model, not a future. `(event)` also works for unconditional replacement. Context is optional but only in third position; use `getSequenceNumber()`, `getOccurred()` or `getCausedBy()` for recorded facts. One reducer instance can handle several sources concurrently; keep state in the return value.

## Start and read

```java
var options = ChronicleOptions.fromConnectionString(connectionString)
    .withArtifactsFrom("example.slots");
var client = BlockingChronicleClient.connect(options);
var store = client.getEventStore("dispatch");
store.awaitRegistration();
SlotState slot = store.getReadModels().getInstanceByKey(SlotState.class, "slot-7");
```

`ChronicleOptions` is in `io.cratis.chronicle`; blocking facades and Java bridges are in `io.cratis.chronicle.java`. Keep the client open while serving. Discovery registers the events, reducer and its inferred read model. Registration completion is **not** an event-processing checkpoint. With automatic registration disabled, use `store.registerAll()` for the discovered set, or, with the event types already registered, `store.getReducers().register(new SlotOccupancy())` to supply an instance yourself (including constructor dependencies). Don't register it twice.

## Configure input and storage

- IDs default to simple class names. Set stable IDs on the reducer and model to survive renames. `@Reducer(eventSequence = "dispatch-input")` overrides the event-log default; a nonempty `@EventSequence("dispatch-input")` on the class takes precedence. There is no `@EventLog` or `@EventStore` annotation: a reducer that names no sequence already reads the event log.
- `@GenerationDelivery(EventGenerationDelivery.Pinned)` on the reducer class pins a generation (needs a kernel that supports pinning).
- Every handler groups by event source ID. `@ContextKey` has no effect; for a different key use a projection: `@FromEvent(key = …)` on a model-bound projection for a key in the payload, or the key in a projection builder.
- `@Tag({"dispatch", "operations"})` labels the reducer without filtering. Repeat `@FilterEventsByTag("confirmed")` with another value to register multiple input tags; `@EventSourceType("slot")` and `@EventStreamType("reservations")` further restrict input. Without these annotations nothing is filtered. **Passive local reads require all configured tags**; use a single tag when the same admission rule must hold on both paths.
- Active is the default. Mark `SlotState` with `@Passive` or set `@Reducer(isActive = false)` to register without a sink. The same key lookup on the client hosting that registration fetches matching source history and folds from null. No matching state yields null; a fold failure reaches the caller.
- For a bounded passive report use `ReadModelsJavaBridge.getInstances(store.unwrap().getReadModels(), SlotState.class, 100L)`. The bound is on matching events in sequence order **across sources before grouping**, not rows per source. Omit the count for the full result.

## Batch instead of per-event handlers

Replace both methods with **one** method on the reducer. Repeat `@Observes` for each registered event class. The entries belong to one source; the optional third parameter describes the enclosing delivery, which can contain other sources.

```java
@Observes(SlotReserved.class)
@Observes(ReservationCancelled.class)
public SlotState fold(EventBatch batch, SlotState state, BatchContext page) {
    for (var entry : batch) {
        var context = entry.getContext();
        if (entry.getEvent() instanceof SlotReserved r) {
            if (r.reservation() == null) {
                batch.fail(context, new IllegalArgumentException("Missing reservation"));
                return state; // Reported failure takes precedence over this result.
            }
            state = new SlotState(context.getEventSourceId(), r.reservation());
        } else if (entry.getEvent() instanceof ReservationCancelled c && state != null
                   && state.reservation().equals(c.reservation())) {
            state = null;
        }
    }
    return state;
}
```

`page.getOrigin()`, `getPartitions()`, `getEventCount()`, `getFirstSequenceNumber()`, `getLastSequenceNumber()` and nullable `getDeadline()` describe the page, not the model. `batch.fail(partition, error)` fails from that partition's first entry; passing the event context identifies the failing position. On page deliveries `batch.defer(context, java.time.Duration.ofSeconds(5))` (or pass a partition ID) requests retry for a transient problem. Deferral on a delivery without deferral support becomes a failure; never defer a passive read. `@Reducer(maxConcurrency = 4)` limits parallel partitions; zero uses available processors, negative is invalid.

## Operations and boundaries

Use `FailedPartitionsJavaBridge.getFor(store.unwrap().getFailedPartitions(), SlotOccupancy.class)` to inspect failures. After correcting the cause call `FailedPartitionsJavaBridge.retry(store.unwrap().getFailedPartitions(), SlotOccupancy.class, "slot-7")`. Only when deliberately abandoning pending history, use `ObserversJavaBridge.fastForward(store.unwrap().getObservers(), SlotOccupancy.class)` and inspect its outcome. The class overload resolves the declared observer and sequence.

## Definition errors

Registration rejects a mis-shaped reducer; fix the class instead of catching.

| Exception | Cause |
| --- | --- |
| `ObserverHasNoHandlers` | No handler found: usually a missing `@EventType` on the event or a non-public method |
| `InvalidHandlerSignature` | First parameter is an event, but another parameter is one the client cannot supply |
| `ObservesOnlyOnBatchMethods`, `BatchContextOnlyForBatchMethods` | `@Observes` or `BatchContext` on a per-event handler |
| `BatchMethodObservesNothing`, `BatchMethodObservesUnknownEventType` | A batch method without `@Observes`, or naming a class without `@EventType` |
| `InvalidBatchMethod` | A batch method with an unsupported parameter or return type |
| `ReducerHasMoreThanOneBatchMethod`, `ReducerMixesBatchAndPerEventMethods` | More than one batch method, or a batch method next to per-event handlers |
| `PartitionNotInBatch` | `fail`/`defer` called for a source the batch holds no events for (thrown while handling) |

**Not supported in this SDK:**

- Model-owned static reducers — use a separate `@Reducer` instance. Reducer middleware and per-delivery activation are not available: a discovered reducer is created once, at registration, by the client's artifact activator (parameterless construction unless the application supplies a container-backed activator), so give that single instance its dependencies up front or register an instance yourself.
- Source-store selector — subscribe the local store to the foreign outbox and observe the local inbox sequence instead. No definition-version marker; keep events compatible and plan an explicit rebuild for changed semantics.
- Reducer page-count, byte-size and fill-delay settings — bound partition concurrency instead. Replay begin/end callbacks are not dispatched to reducers; keep folds independent of lifecycle signals.
- Reducer-specific replay or catch-up wait — use `cratis-chronicle-inspect-observer` to inspect running state, last handled position and failures or request a rebuild. Neither fast-forward nor waiting for registration rebuilds a model.

## Store reducer state in an external service

The sink is declared on the reducer's read model type, so it works for a reducer as for a projection: `@ExternalServiceSink(service, upsert, read, remove, replay)`. While a replay runs, the fold starts from empty state instead of reading the service; Replay is derived from the write operations unless stated: allowed when every one is idempotent (the author's per-operation statement; HTTP implies it from the verb, a gRPC write must state it), otherwise the reducer is non-replayable; `ExternalServiceReplay.Disallowed` always makes it non-replayable and `Allowed` is refused over a write that is not idempotent. Declaration, service registration and refusals: `cratis-chronicle-project-view` (this SDK's reference, "Store the read model in an external service").

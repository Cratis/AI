# React to a fact in Java

## Contents

- Subscription and replay
- Handler arguments and middleware
- Return facts instead of invoking a receiver
- Bulk work and partial settlement
- View changes instead
- Inspect and recover
- Definition errors
- Not supported in this SDK

Use the Chronicle JVM client with a connected event store, registered `@EventType` classes and reactor artifacts discoverable by the host. Names below are illustrative. For an external effect that should happen only for new dispatches:

```java
import io.cratis.chronicle.events.EventContext;
import io.cratis.chronicle.events.EventType;
import io.cratis.chronicle.observation.*;

@EventType record ParcelDispatched(String destination) {}

@Reactor(id = "dispatch-notices")
@StartAtTail
@OnceOnly
public class DispatchNotices {
    private final Carrier carrier;
    public DispatchNotices(Carrier carrier) { this.carrier = carrier; }

    public void notifyCarrier(ParcelDispatched event, EventContext c) {
        var receipt = new NoticeKey("dispatch-notices", c.getEventStore(), c.getNamespace(),
            "event-log", c.getEventSourceId(), c.getSequenceNumber(), "notify-carrier");
        carrier.acceptOnce(receipt, event.destination());
    }
}
```

Configure the host's artifact activator to supply `Carrier`. The receiver must atomically record the structured receipt with the notice. Block until accepted; throw on failure, don't launch a background send. The registered instance is reused. A handler can omit `EventContext` when only its typed event matters. Context also exposes occurrence time, correlation, causation, subject, tags and stream metadata; correlation is not a unique receipt.

Discovery registers on connect. With discovery registration disabled, `new BlockingEventStore(store).registerAll()` runs the discovered set. For a separately managed instance instead, `Job job = new BlockingEventStore(store).getReactors().register(new DispatchNotices(carrier));` (`io.cratis.chronicle.java.BlockingEventStore`, `kotlinx.coroutines.Job`). Don't register the same artifact twice. A job is not a subscription-ready signal. `awaitRegistration()` on the blocking store waits for the first artifact registration pass, not an individual live subscription.

## Subscription and replay

- `@Reactor` alone uses the simple class name. Preserve the deployed ID on rename. The default sequence is `event-log`; forwarded input arrives in `inbox-<source store>`, so choose `@Reactor(id = "dispatch-notices", eventSequence = "inbox-dispatch")` on the receiving store. Standalone `@EventSequence("inbox-dispatch")` takes precedence. This SDK does not provision forwarding: register exactly one subscription with a stable ID for that source, and the producer must publish to its outbox (see `cratis-chronicle-publish-contract` where installed).
- On the class, `@Tag({"shipping", "operations"})` labels the observer, without affecting delivery. `@FilterEventsByTag("express") @FilterEventsByTag("priority") @EventSourceType("parcel") @EventStreamType("dispatch")` requires either tag and both type restrictions. Omit filters for all matching event types. Repeatable labels and tag filters also accept the `@Tags` and `@FilterEventsByTags` containers.
- Without `@StartAtTail` expect catch-up; tail only changes the initial position. Class `@OnceOnly` disables replay; place it on just the effect method to keep other handlers replayable. Neither prevents retry.
- For different behavior during replay, pair the live method with `@Replay public void rebuild(ParcelDispatched event) { cache.record(event); }` on a replayable class. A replay-only type needs no live method. Without an override, replay uses the ordinary handler unless excluded.
- Implement `ICanBeNotifiedAboutReplay` and declare `public void replayBegan(ReplayContext c)` and/or `public void replayEnded(ReplayContext c)` to bracket replay using `c.getPartition()` and `c.getObserverId()`. Either callback may omit its context.
- Pin the declared generation with `@GenerationDelivery(EventGenerationDelivery.Pinned)` on the class (needs a kernel that supports pinning).

## Handler arguments and middleware

Add an `@ReadModel` parameter, e.g. `public void route(ParcelDispatched event, ParcelRoute route)`: the built-in `ReadModelArgument` queries by the triggering event source ID. Handle missing or lagging state. To change lookup or supply another argument, discover a `io.cratis.chronicle.java.BlockingReactorMethodArgumentResolver` implementation. For example, to inject a clock:

```java
public boolean canResolve(kotlin.reflect.KParameter p) {
    return kotlin.jvm.JvmClassMappingKt.getKotlinClass(java.time.Clock.class)
        .equals(p.getType().getClassifier());
}
public Object resolve(kotlin.reflect.KParameter p, EventContext c) {
    return java.time.Clock.systemUTC();
}
```

Custom resolvers precede the model resolver. Only claim parameters you can supply; unmatched parameters fail registration. For per-event instrumentation, discover an `io.cratis.chronicle.java.BlockingReactorMiddleware` with `public void beforeInvoke(EventContext c, Object event)` and `public void afterInvoke(EventContext c, Object event)`. Enter in discovery order; entered middleware unwinds in reverse even on handler failure. Keep blocking hooks quick.

## Return facts instead of invoking a receiver

A registered `@EventType` result appends to the event log under the trigger's source. `void` or `null` appends nothing. Return `io.cratis.chronicle.eventSequences.EventForEventSourceId` for an explicit target. For example, return both a parcel fact and a depot fact from one per-event handler:

```java
public List<Object> recordDispatch(ParcelDispatched event, EventContext c) {
    return List.of(new DispatchRecorded(), new EventForEventSourceId(
        event.destination(), new ArrivalExpected(c.getEventSourceId()), "routes", "inbound"));
}
```

The last two arguments are **output** stream type and ID, not input filters. The two-argument constructor just changes the source. Longer overloads accept source type, tags, occurrence time, subject and causation in that order. E.g. `new EventForEventSourceId(depotId, arrival, "routes", "inbound", "depot", List.of("priority"), time, subject)`. Lists may mix bare and targeted events; keep order stable. Nulls and non-event values produce no fact. A failed append fails handling.

## Bulk work and partial settlement

```java
@Observes(ParcelDispatched.class) @Observes(ParcelRedirected.class)
public void index(EventBatch entries, BatchContext page) {
    for (EventAndContext e : entries) {
        var c = e.getContext();
        try { index.upsert(c.getEventSourceId(), e.getEvent()); }
        catch (Throttled ex) { entries.defer(c, java.time.Duration.ofSeconds(1)); }
        catch (IndexFailure ex) { entries.fail(c, ex); }
    }
}
```

Use only one batch method per type, never alongside a per-event method for that type. Other types can use other methods. Batch methods return `void`; `BatchContext` is optional. Inspect `page.getOrigin()` (Live, CatchUp, Replay, Retry or Unknown), `getPartitions()`, `getEventCount()`, `getFirstSequenceNumber()`, `getLastSequenceNumber()` and nullable `getDeadline()` for the whole page, not the filtered entries. Store, namespace, observer and sequence are on the page. Branch on origin, not `@Replay`, for batch replay; `@OnceOnly` can exclude the batch method.

`fail(c, error)` and `defer(c, duration)` mark the entry's position. Pass a source ID instead to restart at that source's first batch entry. Only report sources present. Earliest reported position wins per partition; throwing fails every participating partition. Unsupported deferral is reported as failure. Even successfully applied entries can repeat; stop processing a troubled partition if later work depends on it.

## View changes instead

For best-effort notifications rather than durable event processing, implement `io.cratis.chronicle.readModels.IReadModelReactor` with public methods such as `added(ParcelRoute route)`, `modified(ParcelRoute route)` or `removed(ParcelRoute ignored, ReadModelChangeset<ParcelRoute> change)`. On removal there is no instance; use `change.getModelKey()`. Register with `new ReadModelReactors(store.unwrap().getReadModels(), store.unwrap().getEventLog()).register(instance)` (`store` a `BlockingEventStore`) and cancel the returned job on shutdown.

## Inspect and recover

With `store` a `BlockingEventStore`, `FailedPartitionsJavaBridge.getFor(store.unwrap().getFailedPartitions(), DispatchNotices.class)` (`io.cratis.chronicle.java`) lists the reactor's failed partitions. Fix the cause, then `FailedPartitionsJavaBridge.retry(store.unwrap().getFailedPartitions(), DispatchNotices.class, partition)`. Only to deliberately abandon the backlog, `ObserversJavaBridge.fastForward(store.unwrap().getObservers(), DispatchNotices.class)` asks the kernel to move the reactor to the tail. An `Accepted` `FastForwardResult` means the request was queued and the reactor has not moved yet; check the failed partitions and effects afterwards. This skips work rather than retrying it. The class overloads resolve the declared ID and sequence; each call also accepts the observer ID as a string, with an event sequence ID as an extra last argument for `retry` and `fastForward`.

## Definition errors

Registration rejects a mis-shaped reactor; fix the class instead of catching.

| Exception | Cause |
| --- | --- |
| `ObserverHasNoHandlers` | No handler found: usually a missing `@EventType` on the event or a non-public method |
| `InvalidHandlerSignature` | First parameter is an event, but another parameter is one the client cannot supply |
| `EventTypeObservedByMoreThanOneMethod` | An event type reaches two methods (two batch methods, or batch plus per-event) |
| `ObservesOnlyOnBatchMethods`, `BatchContextOnlyForBatchMethods` | `@Observes` or `BatchContext` on a per-event handler |
| `BatchMethodObservesNothing`, `BatchMethodObservesUnknownEventType` | A batch method without `@Observes`, or naming a class without `@EventType` |
| `InvalidBatchMethod` | A batch method with an unsupported parameter or return type |
| `PartitionNotInBatch` | `fail`/`defer` called for a source the batch holds no events for (thrown while handling) |

## Not supported in this SDK

- No `@EventLog` or `@EventStore` annotation: a reactor without an explicit sequence already reads the event log, and a source store is never inferred. `@ContextKey` can be applied but nothing reads it, so it changes no key.
- No automatic source-store inbox selection, output-stream annotation, dynamic typed builder or raw delegate subscription. Register compatible typed handlers, select the local sequence explicitly, and wrap routed outputs.
- No per-event activation option or dedicated model-key annotation. Keep services stateless; resolve a different key explicitly.
- No built-in receiver delivery key, effect epoch, guarded multi-target reactor return, general custom result interpreter or occurrence/receipt reactor contract. Use receiver-owned receipts; send decisions requiring concurrency checks to the owning write path instead of returning commands or unguarded facts.
- No reactor page count/byte/delay or partition concurrency controls. Bound downstream work inside the handler without acknowledging early.
- No per-reactor readiness wait, blocking observer-state listing, replay request or quarantine clear. In a live-only test, poll for the handler's effect with a bounded timeout rather than assuming registration means subscribed. Use `cratis-chronicle-inspect-observer` (where installed) for observer state and operator-driven replay.

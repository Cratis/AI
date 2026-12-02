# Publish and receive a contract from Java

Use the JVM client (`io.cratis:chronicle`), a gRPC transport at runtime (for example `io.grpc:grpc-netty-shaded`), and a reachable kernel. Names below are illustrative. Let a visibility-capable producer own the public registration and publish from `dispatch`; Java can configure the receiving `tracking` store. Include the matching class in destination discovery, with the agreed ID, schema and generation:

```java
import io.cratis.chronicle.events.EventType;

@EventType(id = "ParcelCleared")
public record ParcelCleared(String depot) {}
```

`generation` defaults to 1, `tombstone` to false, and an omitted ID uses the simple class name. These are contract metadata, not visibility or a delivery pin.

## Register and verify at the destination

```java
import io.cratis.chronicle.ChronicleOptions;
import io.cratis.chronicle.java.BlockingChronicleClient;
import io.cratis.chronicle.java.EventStoreSubscriptionsServiceJavaBridge;
import static io.cratis.chronicle.java.EventStoreSubscriptionBuilderJavaBridge.withEventType;

// In application startup; use configured connection options outside local development.
try (var client = BlockingChronicleClient.connect(ChronicleOptions.development())) {
    var destination = client.getEventStore("tracking", "pilot");
    destination.awaitRegistration();
    var service = destination.unwrap().getEventStoreSubscriptions();
    String id = "cleared-parcels";
    EventStoreSubscriptionsServiceJavaBridge.subscribe(service, id, "dispatch",
        b -> withEventType(b, ParcelCleared.class));
    var route = EventStoreSubscriptionsServiceJavaBridge.getAll(service).stream()
        .filter(d -> id.equals(d.getIdentifier())).findFirst().orElseThrow();
    var inbox = destination.getEventSequence("inbox-dispatch");
    var rows = inbox.getFromSequenceNumber(0L, "parcel-42");
    // For a delivery test, retry the read up to a deadline; inspect context and raw JSON content.
    // Keep the client open for the lifetime of any consumer.
}
```

These bridges block until the operation returns. Check `route.getSourceEventStore()` and `route.getEventTypesList()`; repeat `withEventType` in the callback for additional approved classes. An unannotated class is silently ignored; **no effective selections means all locally registered event types at registration**, not a dynamic wildcard. Reuse the ID for updates. On intentional retirement call `EventStoreSubscriptionsServiceJavaBridge.unsubscribe(service, id)`; existing inbox rows remain.

Use the same namespace at both ends. Read by key without a type filter when checking both the expected payload (`row.getContent()`) and the absence of private events. On a discovered reactor, add `@io.cratis.chronicle.observation.EventSequence("inbox-dispatch")` alongside `@Reactor` to consume that inbox instead of the event log. Neither annotation provisions the subscription. Check the handler's effect separately.

## Direct sequence access

Only when public registration at the source has been independently verified and remains under its owner's control, the blocking sequence API can write the publication:

```java
var result = source.getEventSequence("outbox").append("parcel-42", new ParcelCleared("north"));
if (!result.isSuccess()) throw new IllegalStateException("Publication rejected");
```

Here `source` is the `BlockingEventStore` for `dispatch` in `pilot`. Use `source.getEventLog()` for private facts. An ordinary append is not an idempotent retry; after an uncertain outcome reconcile before republishing. A successful write does not prove public registration or receipt.

## Other outward integrations

To have the kernel deliver events to an HTTP receiver (webhook), register an external service it may call, or declare a capture that turns external data into events, read [webhooks, external services and captures](java-integrations.md).

## Not supported in this SDK

- Declaring public/private eligibility or external origin: have a capable producer register the public type; never rely on unspecified visibility.
- Origin-inferred forwarding, observer source-store overrides and discoverable subscription definitions: register the explicit route once and select its inbox as observer input.
- Derived event-target publication and its output-sequence override: publish explicitly, or use an event-target-capable producer if change-only fold semantics are required.
- Keyed append-once publication: reconcile ambiguous outcomes or delegate to a publisher with keyed retries.
- Subscription selection by raw ID, named tag or audience: select annotated classes. If recipients must be isolated, use separate public types or have a capable client own the filtered route; consumer-side filtering is too late.
- Pinning a delivered generation: the default is compatible delivery. If a fixed generation is required, register schemas and let a pin-capable client own the definition rather than overwriting it from Java.

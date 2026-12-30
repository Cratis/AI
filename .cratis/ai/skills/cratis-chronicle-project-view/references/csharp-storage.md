# Replay, indexes and sinks of a projection in C#


## Reads during a replay

On the MongoDB, SQL and in-memory sinks a replay rebuilds a materialized read model in a shadow container and promotes it when the replay completes. Until promotion a read by key returns the state from before the replay, and a key that exists only in the rebuilt state reads as missing. The rebuilt state becomes visible for all keys at promotion. Do not treat missing or older data during a replay as a failure; check the projection's state (see [reading and operating](csharp-reading.md)). On MongoDB a read that overlaps the promotion itself can still succeed. When it cannot tell a missing key from a replaced container, it is retried a few times, and only if the promotion still prevents a reliable answer does it fail with an error instead of reporting the instance as missing: retry it after the promotion. A projection that publishes to an event sequence has no shadow container: events it publishes during a replay are readable at once.

## Indexes

```csharp
using Cratis.Chronicle.ReadModels;

[FromEvent<OrderPlaced>]
[CompositeIndex(nameof(CustomerId), nameof(PlacedAt), IsDescending = new[] { false, true })]
public record OrderByCustomer(
    [Key] Guid Id,
    [Index] Guid CustomerId,
    [SetFromContext<OrderPlaced>(nameof(EventContext.Occurred))] DateTimeOffset PlacedAt);
```

- `[Index]` on a member indexes that member; `[Index(IsDescending = true)]` makes it descending. On a child or nested type it indexes the full path.
- `[CompositeIndex(...)]` on the type declares an ordered multi-property index; several are allowed.
- The key is already indexed. Indexes are not uniqueness constraints; uniqueness belongs to an append constraint.
- An invalid declaration (unknown property, repeated property, direction array of the wrong length) fails registration with `InvalidIndexDeclaration`.

## Choose a sink

Materialized read models go to the kernel's default document sink (MongoDB unless the client sets `DefaultSinkTypeId`). To store one read model elsewhere, configure a named sink in the kernel's `sinks` section and put `[Sink("name")]` on the read-model type.

Resolution order: `[Sink]` on the type, then the client's `DefaultSinkName`, then the kernel's `sinks.readModels`, then the kernel storage connection with the client's `DefaultSinkTypeId`. Graphs use `DefaultGraphSinkName`, `sinks.graphs` and `DefaultGraphSinkTypeId` the same way.

```csharp
builder.AddCratisChronicle(configureOptions: options => options.DefaultSinkName = "reporting");
```

- A name the kernel has no configuration for is refused with `UnknownSinkName`. A read model naming a graph sink, or a graph naming a document sink, is refused with `SinkConfigurationIsForAnotherKindOfReadModel`.
- Moving a read model to another sink rebuilds it there through a replay, under the kernel's definition-evolution policy. With a manual policy the new destination stays empty until the recommended replay is run; check it before routing reads there.

To publish state rather than store a document, target a registered event type instead:

```csharp
[EventType, Public] public record ShippingNotice(string Carrier);
public class PublishShippingNotice : IProjectionFor<ShippingNotice>
{
    public void Define(IProjectionBuilderFor<ShippingNotice> builder) => builder.From<OrderShipped>();
}
```

Read the notices from the outbox. For a different destination put `[Cratis.Chronicle.Sinks.PublishTo("notifications")]` on `ShippingNotice`, or select `PublishTo` in explicit event type registration. The event log is not a publication destination. Outbox targets must be public; compliance-bearing target schemas and competing publishers for the same event type and sequence are rejected. Replay can publish again; deleting projected state does not retract an event.

## Store the read model in an external service

Choose this when another HTTP or gRPC system owns the data and Chronicle must keep it current, for example a customer API. The service is the storage: nothing is materialized in Chronicle, and the read model has the shape the service expects. Register the service with write operations first, each stating its idempotency where the verb is not the whole story (`cratis-chronicle-publish-contract`, where installed), then name it on the type:

```csharp
[ExternalServiceSink("CustomersApi", "PutCustomer", Remove = "DeleteCustomer", Read = "GetCustomer")]
public record Customer(string Name, string Email);
```

- The first argument is the registered service and the second its upsert operation. `Read` is required in practice: registration is refused without a read operation, because the previous state always comes from the service. Without `Remove`, a removal is refused and the partition fails with the reason.
- The kernel reads the state back, compares it with the computed state and writes only on a difference, so a change that returns through a capture of the same service ends there. Every call carries an idempotency key and the correlation id.
- **Replay.** `Replay` is not stated by default (`ExternalServiceReplay.Derived`): replay is allowed when every write operation the sink uses, `[ExternalServiceSinkThen]` services included, is idempotent, otherwise the observer is non-replayable. `ExternalServiceReplay.None` is always accepted and makes the observer non-replayable. `ExternalServiceReplay.Allowed` adds nothing the operations do not allow: registration is refused, with a message naming the operation, when a write operation the sink uses is not idempotent. Fix it by declaring that operation idempotent when the service honors the idempotency key, or by leaving `Replay` out or choosing `None`.
- **Three terms.** An *idempotent operation* is the author's statement, on the service's write operation, that repeating it leaves the same result (an HTTP verb implies it: PUT and DELETE yes, POST and PATCH no; a gRPC write must state it). The *idempotency key* is the stable `Idempotency-Key` header or metadata every write carries. The *replay policy* is the sink's `Replay`. Declare operations in `cratis-chronicle-publish-contract`.
- **Several services.** `[ExternalServiceSinkThen(order, service, upsert, Remove =, Read =)]` writes the same state to further services in order (a removal goes in reverse); each needs its own read operation.
- Registration is refused for an unknown service, a service that does not allow writes, an operation with another role and a read model marked `[PII]`, and replay stated `Allowed` over a write that is not idempotent. `[ExternalServiceSink]` with `[Passive]` or `[Sink]` is analyzer error `CHR0085`.
- Listing or observing the instances of such a read model is not supported, nor are bulk writes.
- Done when appending a mapped event makes the service receive one upsert, the same event replayed sends no change that the read-back already matches, and a registration that states `Allowed` over a non-idempotent write is refused naming the operation.

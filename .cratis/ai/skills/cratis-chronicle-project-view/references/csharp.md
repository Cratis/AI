# Projections in C#

## Contents

- Designing the read model
- Default path
- Common mistakes
- Definition diagnostics
- Projection-level options
- Registration and identity
- Reads during a replay
- Indexes
- Choose a sink
- Not supported in this SDK
- Where the rest is

Names in every example (`Order`, `OrderPlaced`, `LineAdded`, `CustomerRegistered`) are illustrative; use the application's own domain language and its own value types instead of the primitives shown.

## Designing the read model

Design the read model from the read it serves, before choosing attributes or the fluent builder.

- **One read model per read task.** A list gets a flat row per item, a detail view one document with its children embedded, a dashboard pre-aggregated values. Build them as separate read models from the same events. Share one read model only when its consumers need the same fields and the same freshness.
- **One read model per screen that needs facts to agree.** Projections advance independently, so two stored read models need not reflect the same position in the event sequence. Do not combine two of them in a query and assume they agree: project one read model that carries everything the screen needs.
- **No normalising in a constructor or property initializer.** A read through `IReadModels` and a read through the storage driver (`IMongoCollection<T>`) do not construct the type the same way, and the stored value can replace an initializer's result. Put defaults in the projection (`[SetValue]`, `WithInitialValues`) and validate before the event is appended.
- **A missing child collection.** Creating the root never writes a child collection: the field is absent until the first child is added, and holds `[]` after the last child is removed. When no value is stored, `IReadModels` returns an empty collection for a non-nullable member of a supported collection type and null for a nullable one; a stored `[]` is returned as `[]` for both. Strings, dictionaries and custom collection types the reader cannot construct are not filled. Declare the member non-nullable unless "never had children" must differ from "now empty". Arc's MongoDB conventions give a supported non-nullable collection on a `[ReadModel]` type read through `IMongoCollection<T>` the same empty collection, unless the type opts out of that convention or the member declares its own default; a filter that runs in the sink must still match both the absent field and `[]`.
- **A type used only as a child or nested object has no lookup of its own.** It is part of its parent's document. Read the parent and select the child, or declare a separate read model.

## Default path

Reference `Cratis.Chronicle` in the server project and connect the host to the intended event store and namespace. Keep the event and model types visible to discovery.

Declare the mapping on the read model with model-bound attributes. The client discovers any type that carries a projection attribute; no marker attribute and no registration call is needed.

```csharp
using System;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.Keys;
using Cratis.Chronicle.Projections.ModelBound;

[EventType] public record OrderPlaced(Guid CustomerId, string Reference);
[EventType] public record OrderShipped(string Carrier);
[EventType] public record OrderCancelled;

[FromEvent<OrderPlaced>]
[FromEvent<OrderShipped>]
[RemovedWith<OrderCancelled>]
public record Order([Key] Guid Id, Guid CustomerId, string Reference, string? Carrier);
```

- The instance key is the event source id of the event. `[Key]` marks the member that holds it.
- AutoMap copies every event property to the read-model member with the same name. `OrderShipped` updates only `Carrier`.
- `[RemovedWith<OrderCancelled>]` deletes the instance whose key is the event source id.

Read it with `IReadModels` (`eventStore.ReadModels`): `GetInstanceById<Order>(orderId)` returns the instance or null. See [reading and operating](csharp-reading.md).

## Common mistakes

- Put model-bound mappings on the read model; do not also register a separate builder for it.
- Use a materialized projection for joins across sources, not a passive projection.

## Definition diagnostics

| Signal | Cause | Fix |
| --- | --- | --- |
| `DuplicatePropertyInProjection` while a fluent definition is built | One `From`, `Join`, `FromEvery` or composite-key block defines the same read-model property or dictionary entry twice | One operation per property in each block |
| CHR0042 (warning) at build | A property is written both locally and by a join. The joined value is re-applied after local mappings and always wins, so the local write cannot reset it once a joined event exists | Give each fact its own property and derive the outcome from both. Suppress only when the join is meant to keep the property fresh |
| A client log warning that remove via join at the root is not supported; nothing is removed | `RemovedWithJoin` declared at the root. The client drops it from the definition it sends, so the kernel never sees it | `RemovedWith` at the root; `RemovedWithJoin` only in a child scope |

## Projection-level options

| Need | Attribute on the read model | Fluent builder |
|---|---|---|
| Read another event sequence than the event log | `[EventSequence("name")]` (`Cratis.Chronicle.EventSequences`) | `.FromEventSequence("name")` |
| Compute on read, store nothing; key must be the event source id | `[Passive]` (`Cratis.Chronicle.ReadModels`) | `.Passive()` |
| Mark the definition non-rewindable; does not block observer replay | `[NotRewindable]` | `.NotRewindable()` |
| Stable projection id | `[Projection("orders")]` (`Cratis.Chronicle.Projections`) | same attribute on the projection class |
| Named sink | `[Sink("reporting")]` (`Cratis.Chronicle.Sinks`) | same attribute on the read model |
| Container (collection or table) name | not supported as an attribute | `.ContainerName("orders")` |
| Initial values for a new instance | not supported as an attribute | `.WithInitialValues(() => new Order(...))` |
| No AutoMap | `[NoAutoMap]` on the type, or on one member | `.NoAutoMap()`; `.AutoMap()` re-enables it in a nested scope |
| Leave a member to the query that serves the model | `[NotProjected]` on the member | not applicable: do not map it |

**Source sequence.** Without an explicit sequence a projection reads the event log, unless its source event types carry `[EventStore]`. A model-bound read model then reads the named store's inbox, or stays on the event log when the named store is the client's own. A fluent projection reads the named store's inbox in every case, also when it is the client's own store: set its sequence explicitly to keep it on the event log. An explicit sequence turns the inference off: `[EventLog]` (`Cratis.Chronicle.EventSequences`) on a model-bound read model selects the event log, and `[EventSequence]` or `FromEventSequence` selects the named sequence. While the sequence is inferred, source event types naming more than one event store are rejected with `MultipleEventStoresDefined`; with an explicit sequence that check does not run.

Label a projection or read model with `[Cratis.Chronicle.Tag("shipping")]` or `[Cratis.Chronicle.Tags("shipping", "operations")]` for discovery, not event filtering.

For an active typed projection that must handle a specific event generation, set `options.EventGenerationDelivery = Cratis.Chronicle.Observation.EventGenerationDelivery.Pinned` in the client options and map the CLR event type for that generation. All clauses must agree on one generation per event type. Compatibility delivery is the default; passive and wildcard definitions retain it.

A passive read folds only the events of the event source whose id equals the requested key; registration and specs still pass when the declaration needs more than that. Do not combine `[Passive]` with:

- **A redirected root key (`key:`, `UsingKey`):** a read by the redirected key reaches no events and returns an empty result, not an error.
- **A join:** the joined event belongs to another event source, so the fold never reads it as an event of its own. The joined values are looked up only when one of the requested source's events sets the joined property, and only from the latest joined event appended before that event. A joined event appended after the last such event is not applied. The result therefore depends on append order: complete in one order, joined properties left at their defaults in the other, and a later change to the joined source does not show.
- **Events from other sources:** they are not read.

Materialise such a view instead. `[Passive]` alone does not make a type a projection; it needs at least one mapping attribute. `[Projection(eventSequence: ...)]` configures fluent projections only; a model-bound read model uses `[EventSequence]`. `[Passive]` together with `[Sink]` is an analyzer error, because a passive read model has no sink.

Chronicle has no synchronous projection: an append does not wait for a stored read model to be updated, so a read made right after it may still return the earlier state, and "immediate projection" means a passive read, computed from events at read time. To decide how a caller reads its own write, see `references/eventual-consistency.md` in `cratis-platform-deliver-slice`.

## Registration and identity

- Automatic discovery submits model-bound read models and `IProjectionFor<T>` definitions on connect. A full set retires omitted projections owned by that application without deleting sink data; runtime registration and discovery batches with local build failures are partial and retire nothing.
- The default projection id is the fully qualified type name of the read model (model-bound) or of the projection class (fluent). Put `[Projection("id")]` on it before renaming or moving the type, using the previous id, so the kernel keeps treating it as the same projection.
- Two local projections cannot share an id; registration fails naming the id and both owners.
- Runtime registration for a type that discovery cannot see: `await eventStore.Projections.Register<Order>()` (model-bound) or `await eventStore.Projections.Register<Order>(builder => builder.From<OrderPlaced>(), id)` (callback-defined).
- Registration is not catch-up. For history-changing mappings, check Workbench replay progress or recommendations under the kernel’s `definitionEvolution` policy. If a retired projection shared the successor’s container, check the recommendation to rebuild that container from the successor alone.
- Release version: the client registers projections under `ChronicleOptions.SoftwareVersion`, which the version guard compares. It defaults to the entry assembly's informational version, so stamp each release with a real `<Version>` in the build. A project that never sets one reports `1.0.0`, which gives no protection, and the client logs a startup warning. To override, set `options.SoftwareVersion` in code or, when registered with `AddCratisChronicle`, the configuration key `Cratis:Chronicle:SoftwareVersion`, or the environment variable `Cratis__Chronicle__SoftwareVersion`. Pre-release versions sort before their release (`2.4.0-rc.1` < `2.4.0`).
- Check `eventStore.Registration.IsSuccess` and `IsRegistering` before relying on startup registration. Inspect `Failures` for artifacts that did not register and `Failure` for an error that stopped the run. One failed definition does not roll back successful ones; fix local build failures before retrying.

- A read model's container name is fixed once it is registered. A registration that gives the same read model another container name, also one differing only in case, is refused, and none of the read models in that registration are changed. The usual cause is a client with a different naming policy: use one naming policy and one container mapping in every client of an event store. To move a read model on purpose, coordinate every client and direct reader, update its definition explicitly (saving the read model in the Workbench does this), deploy matching clients, then rebuild. The explicit update changes routing only; it moves no data.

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

## Not supported in this SDK

- Filtering projection input by event metadata (`[FilterEventsByTag]` is for reactors and reducers) — select declared event types, or give the filtered subset its own producer.
- Event-target preview or enumeration as documents — consume the destination sequence instead.
- Per-stream materialization or collection reads of a stream-scoped model — query a specific source and stream, or design a separate materialized collection.
- A global (cross-namespace) projection — a projection declared with this SDK is namespace-scoped: each namespace has its own instances, and no attribute or builder method changes that. A `Global` definition already stored in an event store writes one instance shared by all namespaces; a graph target stays in the observing namespace. On the MongoDB sink the shared instance is protected against concurrent namespaces only when the read model is keyed by the event source id and maps event properties alone (a counter, a latest value); with another key, a join, children or removal, updates can be lost and the kernel logs a warning. Neither a `Global` nor a `Both` definition can be replayed from a namespace (see Replay in `SKILL.md`). Separately, when a changed `Global` definition needs a rebuild, the kernel records a replay recommendation instead of scheduling the replay; a change that needs no rebuild gives no recommendation.
- Model-bound equivalents of every fluent operation — use the fluent builder for the exceptions in the model-bound reference.

## Where the rest is

- [Model-bound attributes](csharp-model-bound.md): every attribute for mapping, keys, joins, children, nested objects, removal and variants.
- [Fluent builder](csharp-fluent.md): `IProjectionFor<T>` and every builder method, including dictionaries, composite keys and child operations that have no attribute.
- [Reading and operating](csharp-reading.md): `IReadModels`, watching, snapshots, replay, state, ad-hoc queries, waiting.
- [Graph projections](csharp-graphs.md): nodes, edges, views.

A request for a **declarative projection** means the fluent `IProjectionFor<T>` form, not model-bound attributes. Otherwise choose the fluent builder when the read model cannot carry the mapping: the type is shared or owned elsewhere, or the mapping needs a dictionary entry, a composite root key, `FromEventProperty`, `AddChild`, initial values or a container name. A read model has one builder, a projection or a reducer: do not declare both styles for the same type.

Specify a projection with `ReadModelScenario<T>` from the testing package; `cratis-specifications-exercise-backend` teaches it.

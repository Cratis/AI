# Project a document from Java

Use the JVM client (`io.cratis:chronicle`), an event store connected to the intended kernel and discoverable `@EventType` classes. Names are illustrative. An active document uses the client's `defaultSinkTypeId` (MongoDB unless configured otherwise, e.g. by `CHRONICLE_SINK_TYPE`).

```java
import io.cratis.chronicle.events.EventType;
import io.cratis.chronicle.projections.*;
import io.cratis.chronicle.readModels.ReadModel;

@EventType record BinOpened(String binId, String zone) {}
@EventType record BinClosed() {}

@ReadModel
@FromEvent(eventType = BinOpened.class)
@RemovedWith(eventType = BinClosed.class)
class Bin {
    public String binId;
    public String zone;
}
```

Append both events under the bin's id. Creation maps the two matching fields; the **instance key** comes from the event source, independently of the `binId` property. For a payload key, set `key = "binId"` on the relevant class annotations and supply that property on each event. Inspect two different keys after processing, then close one and check only that instance disappeared.

Include the model in artifact discovery. When explicitly registering, `ProjectionsServiceJavaBridge.register(projections, kotlin.jvm.JvmClassMappingKt.getKotlinClass(Bin.class))` takes a Kotlin class token for a model-bound definition, **not** a Java `Class`; for a separate mapping pass `new BinProjection()` instead. Java service bridges live in `io.cratis.chronicle.java`.

- `@Projection(id = "BinInventory", eventSequence = "…")` overrides simple-class-name projection identity and event-log input. Supply only the override needed; place it on the mapping class for a separate definition. `@ReadModel(id = "…", displayName = "…")` names the model, not its projection.
- `@Passive` (`io.cratis.chronicle.readModels`) computes a model-bound view on demand. Use only for source-local mapping. `@NotRewindable` marks the definition non-rewindable; it does not block observer replay.
- `@NoAutoMap` on the model disables same-name mapping. For explicit field mappings use [Java mapping builders](java-mappings.md): the document annotation reader inspects Kotlin property annotations, so a Java field annotation is not a dependable substitute. This differs from the graph reader.
- Mutually exclusive models: `@VariantOf(identity = BinIdentity.class, key = "binId")` and `@EntersOn(eventType = BinOpened.class)` declare membership and activation. Map the real shared id onto `binId`; entering removes sibling variants. Other handlers join existing rows on the shared id. Put common handlers on a discoverable `@GlobalFor(identity = BinIdentity.class)` class; every affected variant needs the target fields.

## Read and maintain the model

With the store's `IReadModelsService models`, use blocking bridges off event-loop threads. A missing instance is `null`.

```java
var bin = ReadModelsJavaBridge.getInstanceByKey(models, Bin.class, key);
var history = ReadModelsJavaBridge.getSnapshotsById(models, Bin.class, key);
var atCount = ReadModelsJavaBridge.getInstances(models, Bin.class, eventCount);
var page = ReadModelsJavaBridge.getMaterializedInstances(models, Bin.class, 0, 25);
var changes = ReadModelsJavaBridge.watch(models, Bin.class, onChange, onError);
ReadModelsJavaBridge.observeMaterializedInstancesPublisher(models, Bin.class, 0, 25)
    .subscribe(subscriber);
```

`BlockingReadModels.getInstanceByKey` is the blocking store facade. Omit `eventCount` for all instances. A materialized page reads storage rather than reconstructing history. `watch` delivers changesets; `observeMaterializedInstances` delivers complete replacement pages to a callback. Cancel callback jobs when finished; a Java Flow subscriber requests demand and cancels its subscription. For externally queried records, authorize first, then `ReadModelsJavaBridge.release(models, instance)` or `releaseMany(models, instances)` returns the instances with protected values released. `dehydrateSession(models, Bin.class, key, sessionId)` ends a known session.

For a change handler implement `IReadModelReactor` and register it explicitly (it is not discovered): `Job job = new ReadModelReactors(store.getReadModels(), store.getEventLog()).register(new BinAlerts());`, cancelling `job` when done. Handlers look like `public void modified(Bin bin, ReadModelChangeset<Bin> change)`; `added` and `removed` are other handler names, and `List<Bin>` selects collection delivery. Do not use this as proof an append is visible.

This client has no observer-completion wait. To read a change just appended, use a `@Passive` read model, which is computed from the events on each read, or let the consumer observe the stored view (`watch`, `observeMaterializedInstances`). Never sleep for a fixed delay and assume the view has caught up.

Inspect `FailedPartitionsJavaBridge.getFor(failedPartitions, projectionId)` when rows lag. `ObserversJavaBridge.fastForward(observers, projectionId)` **skips** backlog; it does not rebuild missed rows. For an ad hoc declaration use `ProjectionsServiceJavaBridge.query(projections, declaration)` (optional third argument: event sequence id); handle `ProjectionQueryResult.Invalid` before consuming entries. This does not install a model. Register graphs and query the graph sink instead. In text, set `automap` or `no automap` in a join’s `with` block to override its scope.

## Graphs

See [Graph declarations and views](java-graphs.md).

## Definition errors

Thrown while the definition is built or registered; fix the declaration.

| Exception | Cause |
| --- | --- |
| `InvalidPropertyForType` | A validated model-bound path names an event or event-context property whose first path segment (compared case-insensitively) does not exist, including a name defaulted from the annotated property (such as `@Join` without `eventPropertyName` on a Kotlin model property). Not checked: `@Join`'s `on` (a read-model property), `@SetFrom` without an event type, and the payload `property` of `@FromEvery` or `@FromAll` |
| `UnknownReadModelProperty` | A builder call names a property the target type does not have |
| `ChildrenOrderingAlreadyDefined`, `ConflictingChildrenOrdering` | A child collection given more than one ordering |
| `VariantMustDeclareEntersOnEvent` | A variant without the event that activates it |
| `GlobalHandlerPropertyNotOnVariant` | A shared (global) handler maps a property one variant lacks |
| `ProjectionRegistrationNotApplied` | The kernel accepted the registration but could not apply it; read `failure` |

## Not supported in this SDK

- No document builder for tags, pinned generation delivery (projections use compatibility delivery), container override, per-model named sink, indexes, query-only fields, event output or explicit initial state. Use store defaults, coordinate storage/index changes with the sink owner, keep query-only data in a response DTO and seed from creation events. Java field initializers are not the kernel seed.
- No distinct `fromEvery` versus `fromAll` mode or switch to exclude children; use explicit event handlers for restricted scope. No scalar-child selector, whole-payload add-child or derived-child inference API: map a concrete child explicitly, or use a reducer for custom shaping.
- No direct event-context key selector on a root `from`; carry an explicit payload key or use a composite key. No Java blocking session-keyed lookup or protected decision-read facade: use ordinary reads for display and guard commands at the owning write boundary.
- No replay or wait call: to replay, run `cratis chronicle observers replay <observer-id>` (the observer id is the projection id; see `cratis-chronicle-cli-operations` where installed), then observe the expected state with a timeout and failure diagnosis. Do not substitute fast-forward. No typed graph traversal execution: query the graph sink instead.

## Store the read model in an external service

Annotate the record or class: `@ExternalServiceSink(service = "customers-api", upsert = "PutCustomer", read = "GetCustomer", remove = "DeleteCustomer")` (`io.cratis.chronicle.sinks`); it serves a projection and a reducer. `replay` is optional and only narrows what the operations allow: `Derived` (the default) allows replay when every write operation the sink uses is idempotent, otherwise the observer is non-replayable; `Disallowed` always makes it non-replayable; `Allowed` is refused at registration, naming the operation, over a write that is not idempotent. Three terms: an *idempotent operation* is the author's statement on a write operation that repeating it leaves the same result (HTTP implies it from the verb, PUT and DELETE yes, POST and PATCH no; a gRPC write must state it); the *idempotency key* is the stable header or metadata every write carries; the *replay policy* is the sink's `replay`, which only narrows what the operations allow. Register the service first through `ExternalServicesServiceJavaBridge.register(store.getExternalServices(), name, builder -> { builder.http(url).allowWrites().httpPutUpsert("PutCustomer", "/customers/{key}", op -> { op.withHeader("X-Source", "chronicle"); return Unit.INSTANCE; })...; })`, with `httpDeleteRemove`, `httpGetRead` (one per verb; `op.idempotent()` or `op.notIdempotent()` overrides the verb), `grpcUpsert(name, "pkg.Service/Method", "id", ExternalServiceIdempotency.Idempotent, "customer")`, `grpcRemove(name, method, keyField, ExternalServiceIdempotency.Idempotent)` and `grpcRead`; `op.withoutBody()` sends no body. `remove` is optional (without it a removal fails the partition); `read` is required. Register the service with `allowWrites` and its operations first. The kernel refuses an unknown service or operation, a service that does not allow writes, an operation of another role and a read model with personal data. Not available: listing or observing instances (the kernel holds none), bulk writes and ETag concurrency.

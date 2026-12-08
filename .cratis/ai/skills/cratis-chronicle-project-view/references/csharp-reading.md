# Reading and operating projections in C#

## Contents

- Read instances
- Watch and observe
- Wait for a projection
- Operate a projection
- Ad-hoc declaration query

`IReadModels` is `eventStore.ReadModels`; `IProjections` is `eventStore.Projections`.

## Read instances

| Call | Returns |
|---|---|
| `ReadModels.GetInstanceById<Order>(key)` | One instance, or null when it was never created or was removed. The read for a passive projection. |
| `ReadModels.GetInstances<Order>()` | All instances; `eventCount:` caps the history that is folded. |
| `ReadModels.Materialized.GetInstances<Order>(skip, take)` | A page from the sink; default skip 0, take 50 (also for observed pages). |
| `ReadModels.GetSnapshotsById<Order>(key)` | `ReadModelSnapshot<Order>` per correlation group: `Instance`, `Events`, `Occurred`, `CorrelationId`. |

`key` is a `ReadModelKey`; a `string`, `Guid` or `EventSourceId` converts to it implicitly. A composite key record does not convert, and a string form of it is not a safe `GetInstanceById` key on MongoDB or SQL. Look a composite-keyed instance up by its named key parts instead: the kernel's `FindByCompositeKey` read-model lookup (gRPC service `ReadModelLookups`, also used by the Workbench) takes the read model id and each part by name as a JSON literal, for a materialized read model on either sink. It reports not found, invalid key or ambiguous legacy key rather than guessing. The C# client has no wrapper for it.

Use `ReadModelSessionId.New()` for a reusable read session: pass `sessionId` to `GetInstanceById<Order>(key, sessionId)` and finish with `await models.DehydrateSession(sessionId, typeof(Order), key)` on the same `IReadModels models`. This does not guard an append.

A source can declare a named stream with `[Cratis.Chronicle.EventSources.EventStream("Shipments")]` on its `IEventSource` definition. Scope a model to one such stream:

```csharp
[Cratis.Chronicle.ReadModels.EventStream<OrderSource>("Shipments")]
[FromEvent<OrderShipped>]
public record Shipment(Guid Id, string Carrier);

// sourceId is EventSourceId; shipmentId is EventStreamId.
var shipment = await models.GetInstanceById<Shipment>(sourceId, shipmentId);
```

The attribute implies passive. The key is still the source id; a key-only read is refused rather than mixing stream instances.

Always pass one concrete stream id. `EventStreamId.Default` does not narrow by stream id: the read folds every stream id of the declared stream type for that source, so it succeeds but returns a cumulative result. A per-stream model has no stored collection, so `GetInstances`, snapshots, `Observe`, `Watch` and `GetWatcherFor` are refused; serve lists through materialized paging or collection observation on a materialized read model.

When protected fields must be released, `await models.Release(order)` or `await models.Release<Order>(orders)` decrypts annotated fields using the instance's subject (falling back to `Id`). Missing subject or failed release can leave the instance unchanged.

For command decisions, use `eventStore.GetDecisionReads().Admit<Order>()` to assess a shape, then `Get<Order>(key)` in an ambient unit, `GetFor<Order>(unit, key)` for an explicit unit, or `GetDetached<Order>(key)` with a guarded append. Do not substitute a session or a passive display read. See `cratis-chronicle-protect-decision`.

## Watch and observe

```csharp
using var subscription = eventStore.ReadModels
    .Watch<Order>()
    .Subscribe(changeset =>
    {
        if (changeset.Removed || changeset.ReadModel is null) return;
        Console.WriteLine($"{changeset.ModelKey}: {changeset.ReadModel.Reference}");
    });
```

- `Watch<T>()` emits a `ReadModelChangeset<T>` per change: `Namespace`, `ModelKey`, `ReadModel`, `Removed`, `ChangeType` (`Added`, `Modified`, `Removed`) and `ChangeContext`. `ChangeContext` is an `EventContext` built for the change, not the context of the causing event: it holds the model key as event source id together with the sequence number, correlation id and time of the causing event, and its event type and other identity fields are defaults. A changeset carries no previous state: keep the last value per key to compare. A read model from an active reducer reports changes the same way, including `Added`; for a passive reducer every non-removal is `Modified` and `ChangeContext` holds only the model key.
- When `RemovedWithJoin` removes a child from several parents, the change for an affected parent carries its full state after the removal, with `ChangeType` `Modified` and `Removed` false. There is no per-child change, and changes are grouped per parent: several removals handled together give at most one change for that parent. A parent that no longer exists gives none, and neither does a parent whose root has not been initialised yet, unless the projection only maps children.
- `Observe<T>(filter)` emits the whole collection on each change; the filter runs in the client and does not page on the server.
- `Materialized.ObserveInstances<T>(skip, take)` emits one stored page on each change.
- Subscribe before appending and keep the subscription for as long as the consumer needs updates.

When startup ordering matters, subscribe to `models.GetWatcherFor<Order>().Observable`, start that watcher and await its `Subscribed` task before appending. Stop it when its owner is finished.

For a discovered consumer of stored snapshots rather than individual change-stream notifications:

```csharp
[Materialized]
public class StoredOrders : IReadModelReactor
{
    public void Added(Order order) => Console.WriteLine(order.Reference);
}
```

`Added`, `Modified` and `Removed` react to inferred differences across complete snapshots. Intermediate changes may coalesce; do not use this as a reliable event handler. Omit `[Materialized]` for a change-stream reactor.

Both kinds dispatch each change without awaiting earlier ones, so handlers can run concurrently and completion order is not guaranteed. A handler exception is only logged: no retry, no failed partition. With `[Materialized]`, each start compares against an empty first snapshot, so every existing instance is reported as `Added`; `Added` does not mean "just created". Its `EventContext` carries only the model key, with no causing event sequence number. Make handlers idempotent.

## Wait for a projection

A successful append does not mean the read model is updated. When a caller must read its own change:

```csharp
using Cratis.Chronicle.Observation;

var result = await eventStore.EventLog.Append(orderId, new OrderPlaced(customerId, "A-1"));
if (!result.IsSuccess) return;
var completion = await result.WaitForCompletion();
if (!completion.IsSuccess) return;
```

Check `result.IsSuccess` before waiting and `completion.IsSuccess` before querying. Waiting does not make the append and the query atomic. For tooling, `eventStore.Projections.GetHandlerFor<OrderProjection>()` returns a handler with `WaitTillActive()`, `WaitTillSubscribed()` and `WaitTillReachesEventSequenceNumber(number)`, each with an optional timeout. Use `handler.WaitForState(runningState)` for a specific state.

## Operate a projection

| Call on `IProjections` | Effect |
|---|---|
| `Replay<TProjection>()`, `Replay(projectionId)` | Rebuild from the start of the sequence; returns a job id. Call it from code for automation; an operator-driven replay goes through the CLI (`cratis-chronicle-cli-operations` where installed) or the Workbench. |
| `FastForward<TProjection>()`, `FastForward(projectionId)` | Skip the unhandled backlog and discard failed partitions. Nothing is repaired; use only to abandon that backlog. |
| `GetStateFor<TProjection>()`, `GetStateForModel<TReadModel>()` | `ProjectionState`: running state, subscribed, next, last handled and tail sequence numbers. |
| `GetFailedPartitionsFor<TProjection>()`, `GetFailedPartitionsForModel<TReadModel>()` | Partitions that stopped on a failing event. |
| `GetProjectionIdFor<TProjection>()`, `GetProjectionIdForModel<TReadModel>()` | The deployed projection id. |

After an authorized replay, reject `JobId.NotSet`: there is no accepted job to wait for. With `using Cratis.Chronicle.Jobs;`, call `var job = await eventStore.Jobs.WaitTillJobCompletesOrIsDeleted(jobId, timeout);`. A timeout is inconclusive. If a job is returned, require `job.Status == JobStatus.CompletedSuccessfully`. The command job can disappear and its completion means the replay started, not that the rebuild finished. In either case, wait with a deadline for the target projection to leave replay and handle the expected position, check its failed partitions, and read back the expected rebuilt result.

Diagnosis of a stuck or failed projection is taught by `cratis-chronicle-inspect-observer` (where installed).

## Ad-hoc declaration query

`await projections.Query(declaration, eventSequenceId)` runs a projection declaration without registering it and returns a `ProjectionQueryResult` whose `ReadModelEntries` contains one JSON string per instance. It reads at most 1,000 matching events from the start of the sequence, stores nothing and throws `UnableToQueryProjection` for an invalid declaration. Use it for small, bounded investigations only. Register graphs and query the graph sink instead. In text, set `automap` or `no automap` in a join’s `with` block to override its scope. Keep the declaration as the source of truth; code generation loses the override.

For example, with a registered `Shipping.ParcelTotals` model and an event containing `Units` and `UnitWeight`, preview the accumulated weight without introducing a stored collection:

```csharp
var preview = await projections.Query("""
    projection ParcelWeights => Shipping.ParcelTotals
      from ParcelLoaded
        add Weight by Units * UnitWeight
    """);
foreach (var json in preview.ReadModelEntries) Console.WriteLine(json);
```

Match registered identifier and property casing. Do not confuse this preview with `ProjectionResult<T>` (state `ReadModel`, `ProjectedEventsCount`, `LastHandledEventSequenceNumber`); `Query` returns JSON entries, not progress or a guard.

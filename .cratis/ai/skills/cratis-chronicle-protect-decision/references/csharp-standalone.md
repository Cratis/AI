# Guard a standalone append

Choose this path for a writer outside the Arc command pipeline. Use the same `IEventStore` (including namespace) for the decision and write. Import `Cratis.Chronicle`, `Cratis.Chronicle.Events`, `Cratis.Chronicle.EventSequences` and `Cratis.Chronicle.ReadModels`. Here `source` is the trip's `EventSourceId`, and the enclosing method returns `Task<bool>`:

```csharp
var stock = await eventStore.GetDecisionReads().GetDetached<TripCapacity>(source.Value);
if (!stock.IsProtected || stock.Instance is not { Available: > 0 }) return false;

var result = await eventStore.EventLog.AppendMany(
    [new EventForEventSourceId(source, new SeatReserved())],
    guardedBy: [stock]);
return result.IsSuccess;
```

The detached read alone doesn't guard a write: the append must carry it. To distinguish a stale decision from other failures, inspect `result.GetDecisionConflicts([stock])`. Read again and re-evaluate the rule before attempting another append.

## Keep nested appends inside the transaction or receipt

In a custom owner, open `IUnitOfWork.RefuseImmediateAppends()` before invoking callbacks. A native immediate append throws `ImmediateAppendRefused` before transport, even through an already captured sequence. The refusal lasts until the owning frame is disposed, not merely until commit. This is separate from read protection.

```csharp
var captured = eventStore.EventLog;
var unit = eventStore.UnitOfWorkManager.Begin(correlationId);
using var refusal = unit.RefuseImmediateAppends();
unit.UseEffectReceipt(key, response);
await captured.Transactional.Append(source, fact);
await refusal.Commit();
// Inspect the unit’s commit result before reporting success.
```

This example assumes no existing completion owner or enforced reads. If the unit already has a completion owner, keep that path and hold the refusal frame through completion. Borrowers may stage events but must not commit or roll back. In a spec, capture the sequence before opening the frame; attempt an immediate append through it, assert refusal with no write, then verify the transactional fact and receipt commit together. Check the refusal still holds between commit and disposal.

## Acquire the read

Use the configured `Cratis.Chronicle` client with discovered event and model types, connected to the kernel. `var reads = eventStore.GetDecisionReads();` selects this store and namespace. Start with `reads.Admit<TripCapacity>()`: check `IsAdmitted` and `Reason`. `reads.Describe<TripCapacity>()` also lists `EventTypes` and `UsesPinnedGenerationDelivery`. Neither operation contacts the kernel. The same key-only API admits deterministic source reducers without event filters or constructor dependencies other than logging; generation delivery and dispatch must cover every fetched event.

- `await reads.Get<TripCapacity>(source.Value)` enrolls on the current unit; without a unit use `GetFor<TripCapacity>(unit, source.Value)` or the detached path above.
- For a declared stream on an `IEventSource` definition, annotate a source-keyed projection model with `[Cratis.Chronicle.ReadModels.EventStream<Trip>("Departures")]`. It is implicitly passive. Events lacking the declared source type are outside both fold and guard.
- Check `reads.AdmitForStream<DepartureCapacity>()`. Call `await reads.GetFor<DepartureCapacity>(unit, source, streamType, streamId, sourceType)` with the declared stream and source types. `Get` and `GetDetached` accept the same route without `unit`. For an ordinary stream-scoped projection the source type is optional; pass it if it bounds the decision. Never pass an all-stream selector.
- `unit.AddDecisionRead(read)` enrolls a detached result; `unit.HasEnrolledDecisionReads` reports enrollment, not ownership. To validate with no events, commit the enrolled unit or call `await eventStore.EventLog.AppendMany([], guardedBy: [read])`. Treat `DecisionReadValidateOnlyNotSupported` as failure, not success.
- `DecisionReadRefused.Reason` diagnoses an invalid key, inadmissible model, missing or mismatched definition, unsupported delivery/stream or incomplete fold. That is not a racing append. On conflict `GetDecisionConflicts` identifies the model and key; conflicting event type and position are optional, especially when several reads share a predicate.

## Complete as owner

In a custom orchestrator (not an Arc handler), use the native `Cratis.Chronicle.Transactions.UnitOfWork` and open enforcement **before** any enrollment:

```csharp
using var unit = (UnitOfWork)eventStore.UnitOfWorkManager.Begin(correlationId);
using var frame = unit.EnforceReadProtection();
var owner = unit.ClaimDecisionReadCommitOwnership();
try
{
    var read = await reads.GetFor<TripCapacity>(unit, source.Value);
    if (read.Instance is not { Available: > 0 })
    {
        await unit.RollbackAsOwner(owner);
        return false;
    }
    unit.AddEvent(EventSequenceId.Log, source, new SeatReserved(), Causation.Unknown());
    await unit.CommitAsOwner(owner);
    return unit.IsSuccess;
}
catch
{
    if (!unit.IsCompleted) await unit.RollbackAsOwner(owner);
    throw;
}
```

`Causation` is in `Cratis.Chronicle.Auditing`. Inspect `unit.GetDecisionConflicts()` on a refused commit; don't translate every failure into “no seats.” Set `ChronicleOptions.UnitOfWorkLifecyclePolicy` to `UnitOfWorkLifecyclePolicy.Strict` to reject staging during or after completion even outside enforced units (default `Compatibility`).

In a request owned by Chronicle ASP.NET Core middleware, obtain `HttpContext.Features.Get<IUnitOfWorkCompletionFeature>()` (`Cratis.Chronicle.AspNetCore.Transactions`); require the feature, then `var unit = await feature.CommitAsync();` **before writing the response**. Inspect `unit.IsSuccess` and conflicts. Don't claim the request's unit yourself.

## Run a nested invocation under the frame

Under an enforced frame, raw reads and `GetDetached` are refused unless the frame's unit opens a read allowance: `using var allowance = unit.AllowReads(ReadAllowance.Advisory, "shown to the dispatcher only");` (`Cratis.Chronicle.Transactions`; the reason must be non-empty). `Advisory` guards nothing; `Contributed` is for a read you enroll with `unit.EnrolContributedRead(...)` before using its value. Neither permits an immediate append.

Allowances follow the async flow, so a nested invocation your host runs under the same frame (one handler invoking another) would inherit the caller's allowance. Suspend it for the nested invocation:

```csharp
using (unit.SuspendReadRegions())
{
    await RunNestedInvocation();
}
```

Inside the suspension, reads are refused as if no region were open; regions the nested invocation opens itself apply as usual. Disposal restores the caller's regions without ending protection or removing any enrolled guard. Suspensions nest. Call it on the frame's unit; another unit throws `ReadProtectionUnitMismatch`. Arc's command pipeline already does this for nested commands.

## Not supported in this SDK

- Stream-scoped reducer decisions: use an admitted stream-scoped projection or decide over the whole source with a source reducer.
- Joining, hierarchical, payload-keyed or open-ended projection decisions: remodel the facts into finite source-keyed histories and guard each dependency; do not substitute a materialized query.
- A protected decision spanning stores, namespaces or sequences: route the intent to an owner with one atomic decision boundary.

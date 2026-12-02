# Inspect observer delivery in C#

## Contents

- Compare the registration and checkpoint
- Inspect subscription and tail
- Check the affected partition
- Append-completion wait
- Check a reported replay or catch-up
- Change calls an operator may authorize
- Not supported in this SDK
- Recover a failed partition

Use the `Cratis.Chronicle` package and the application's connected `IEventStore` (`Cratis.Chronicle`), scoped to the write's store and namespace. Names below are illustrative. Start with the successful append's `result.SequenceNumber` (`write`), its sequence ID (`sequence`), the configured observer ID (`id`) and its expected partition key (`key`). Don't append another event to test delivery.

## Compare the registration and checkpoint

```csharp
var rows = await eventStore.Observers.GetAll();
var row = rows.SingleOrDefault(r => r.Id == id && r.EventSequenceId == sequence);
if (row is null) return; // Check scope and registration, not lag.
var last = row.LastHandledEventSequenceNumber;
var next = row.NextEventSequenceNumber;
bool? behind = last.IsActualValue && write.IsActualValue ? last.Value < write.Value : null;
var activity = (row.Type, row.RunningState, row.RunningStateChangedAt, row.HandledEventCount);
```

Don't turn a failed read into an empty list. On the registering host, `await eventStore.WaitForRegistration()` (`Cratis.Chronicle.Registrations`) waits for the local registration run: inspect its `IsSuccess`, `Failure` and `Failures` rather than treating a wait timeout as an artifact failure.

`RunningState` is `Active`, `Suspended`, `Replaying`, `Disconnected`, `Quarantined` or `Unknown`; a null transition time means unavailable. `HandledEventCount` measures activity. `next` is expected, not handled. Check `IsActualValue` before displaying or comparing any position: zero is real; `BeforeFirst`, `Max` and `Unavailable` are not. Even `behind == false` does not prove partition success.

## Inspect subscription and tail

On a host that knows the artifact, read its state rather than inferring a subscription from the list:

```csharp
var handler = eventStore.Reactors.GetHandlerFor<DispatchNotice>();
var inputs = handler.EventTypes; // Configured event types and generations on this host.
var state = await handler.GetState();
var delivery = (state.IsSubscribed, state.RunningState, state.LastHandledEventSequenceNumber,
                state.NextEventSequenceNumber, state.TailEventSequenceNumber);
```

- For a reactor or reducer use `eventStore.Reactors.GetStateFor<DispatchNotice>()` or `eventStore.Reducers.GetStateFor<StockBalanceReducer>()` (await either). Both accept a runtime `Type` instead. Their registered handlers also expose `GetState()`, `GetFailedPartitions()` and `EventTypes`; use `GetHandlerById(id)` on the corresponding collection with the reactor or reducer ID when there is no convenient CLR type.
- For a projection use `await eventStore.Projections.GetStateFor<StockListingProjection>()`; for a model-bound projection use `GetStateForModel<StockListing>()` or `GetStateForModel(typeof(StockListing))`. The model lookup also works for a fluent projection. `GetProjectionIdForModel<StockListing>()` on the same collection resolves its configured ID. `eventStore.Projections.GetHandlerFor<StockListingProjection>()` returns the registered handler with `Id`, `GetState()` and `GetFailedPartitions()`.
- For the whole event log's tail use `await eventStore.EventLog.GetTailSequenceNumber()` only when that is the sequence in question. To restrict the tail to an observer's inputs, call `GetTailSequenceNumberForObserver(typeof(DispatchNotice))` on the sequence, or pass `filterEventTypes: inputs` when you already hold the event types. No tail is a checkpoint.
- For webhook **definitions**, `await eventStore.Webhooks.GetAll()` lists the store's definitions, not live namespace subscriptions. Match `Identifier` and `EventSequenceId`; inspect `EventTypes`, `GenerationDelivery`, `IsActive` and `IsReplayable`. Replay policy is not replay status; don't export the target definition.

## Check the affected partition

```csharp
var failures = await eventStore.FailedPartitions.GetFailedPartitionsFor(row.Id);
foreach (var failure in failures.Where(f => f.Partition.Value == key))
{
    var identity = (failure.Id, failure.ObserverId, failure.Partition);
    var flags = (failure.IsResolved, failure.IsQuarantined);
    foreach (var attempt in failure.Attempts.OrderBy(a => a.Occurred))
    {
        var evidence = (attempt.Occurred, attempt.SequenceNumber, attempt.Kind);
        // Messages and StackTrace are private diagnostics, not report fields.
    }
}
```

`IsResolved` separates history from unresolved failures; `IsQuarantined` can be null (unknown). A different partition or attempt position does not identify this write. `Kind` is `Handling`, `Timeout`, `Disconnected` or `Unknown` (default); don't infer rejection from a timeout. With no matching failure, verify the persisted result or external effect independently.

- For a cross-observer incident use `await eventStore.FailedPartitions.GetAllFailedPartitions()` in this namespace. For a known reactor or reducer use its collection's `GetFailedPartitionsFor<T>()` or `GetFailedPartitionsFor(typeof(T))`.
- For projections use `eventStore.Projections.GetFailedPartitionsFor<StockListingProjection>()` or `GetFailedPartitionsForModel<StockListing>()`; the latter accepts a runtime model `Type` too. `GetFailedPartitionsFor(Type)` accepts either projection or model type.

## Append-completion wait

Only the original accepted append result can wait: `var completion = await result.WaitForCompletion();` (`Cratis.Chronicle.Observation`) waits for observers of the appended event types. Inspect `IsSuccess`, `TimedOut`, `OutstandingObservers` and `FailedPartitions`; timeout with no recorded failure is inconclusive. Both completion and registration waits accept a `TimeSpan`; the default is five seconds unless overridden by `CHRONICLE_TEST_TIMEOUT_SECONDS`, or infinite with a debugger attached.

## Check a reported replay or catch-up

```csharp
var jobs = await eventStore.Jobs.GetJobs(); // Identify the matching operation, not just the newest job.
var job = await eventStore.Jobs.GetJob(jobId);
if (job is not null)
{
    var summary = (job.Type, job.Status, job.Progress);
    var steps = (await job.GetJobSteps()).Select(s => (s.Id, s.Type, s.Status, s.Progress));
}
```

Use the correlated job ID. Missing detail does not establish completion. For definition changes apply the shared policy table, then verify the actual job and result. Stop before retrying, replaying, fast-forwarding or changing a job.

## Change calls an operator may authorize

These are not inspection. Run one only on an explicit, authorized request, after the evidence above, and read the state again afterwards.

| Call | Result to check |
| --- | --- |
| `await eventStore.Jobs.Stop(jobId)` / `Resume(jobId)` | `JobCommandResult`: `Accepted`, otherwise `Refusal` is `NotFound`, `JobIsCompleted`, `JobIsNotRunning`, `CouldNotPersist` or `NotResumed`. Accepted is not finished |
| `await eventStore.Jobs.Delete(jobId)` | Nothing; a later `GetJob` returning null does not tell success from cleanup |
| `await eventStore.Observers.Remove(observerId)` | `ObserverRemovalResult`: `IsRemoved`, otherwise `Outcome` is `ObserverNotFound`, `ObserverActive` or `ObserverSubscribed`, and `BlockingNamespace` names where |

- **Job status** is `PreparingJob`, `PreparingSteps`, `StartingSteps`, `Running`, `CompletedSuccessfully`, `CompletedWithFailures`, `Stopped`, `Failed` or `Removing`.
- **Waiting for a job** (`Cratis.Chronicle.Jobs`): `await eventStore.Jobs.WaitTillJobProgressCompleted(jobId, timeout)` returns the job once its progress is complete, which can include failed steps: check `Status`. `WaitForJobsToDrainSuccessfully(timeout)` waits for no jobs to remain and throws `JobFailedWhileWaiting` (with the failed `Job`) as soon as one fails. The default timeout is the same as for the append-completion wait. An expired wait throws `TaskCanceledException`; a job that was cleaned up before the wait saw it also ends that way.
- **Removing an observer** is for one whose declaring code is gone and that stays `Disconnected`. It covers every namespace of the store and is refused while the observer runs or has a subscribed client anywhere: stop the declaring application first. Read model data and sink storage are left untouched.
- Retry, quarantine clearance, replay and fast-forward for a reactor are in `cratis-chronicle-react-to-fact`.

## Not supported in this SDK

- **Generic single-observer detail by arbitrary ID and sequence** on `Observers`: filter `GetAll()` for the checkpoint; use the typed state reads above or scoped Workbench for further inspection.
- **Owner, subscribed event types/generations and replayability on the observer list row**: check the owning service's deployed definition and applicable handler or webhook metadata. Don't infer these from `Type`, progress or `RunningState`.

## Recover a failed partition

For handler-side page processing, see [pages and recovery](../../cratis-chronicle-react-to-fact/references/csharp-pages.md). After repair and authorization, use the registered reactor type and the partition from its failure record:

```csharp
using System.Threading.Tasks;
using Cratis.Chronicle;
using Cratis.Chronicle.Observation;
using Cratis.Chronicle.Reactors;

public static class Recovery
{
    public static Task<ReactorPartitionRetryOutcome> Retry<T>(IEventStore store, Partition partition)
        where T : IReactor => store.Reactors.RetryFailedPartitionFor<T>(partition);
}
```

`Started` means recovery started; `Accepted` means a job was accepted. Neither proves completion. `PartitionNotFound` means no matching failure; `ObserverQuarantined` and `PartitionQuarantined` identify different fences. Treat `Unknown` and unrecognized values as inconclusive. Re-read `await store.Reactors.GetFailedPartitionsFor<T>()` and inspect `IsResolved`, `IsQuarantined` and `Attempts` on the matching `Partition`.

With explicit authorization, `await store.Reactors.ClearFailedPartitionQuarantineFor<T>(partition, retryImmediately: false)` requests clearance of only the partition fence, without an immediate retry; automatic retries then resume on the normal retry schedule. The default also requests an immediate retry. Read `Outcome` (`Cleared`, `NotFound`, `NotQuarantined`, `Accepted`, `Unknown`); `Accepted` does not confirm clearance. Examine `RetryOutcome` only for `Cleared` when an immediate retry was requested; it does not prove recovery completed. These extensions require an `IReactors` implementation supporting `IReactorPartitionRecovery`.

**Common mistakes:** Don't use these reactor extensions on `store.Projections` or `store.Reducers`; neither offers per-partition retry. Their `Replay<T>()` requests a whole replay: retain the returned job ID and follow it with the jobs reads above.

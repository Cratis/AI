# Inspect a Go observer

## Contents

- Registration and progress
- Partition evidence
- Append-completion wait
- Jobs
- Not supported in this SDK
- Recover a failed partition

Use the writer's scoped `*chronicle.EventStore` from `github.com/cratis/chronicle.go`. With an existing client, `client.EventStore(ctx, storeName, chronicle.WithNamespace(namespace))` selects that scope; check the error. Omitting the namespace selects `chronicle.DefaultNamespace`, not necessarily the writer's namespace. Names below are illustrative.

## Registration and progress

Given the expected observer `id` (`observation.ID`), `sequence` (`events.SequenceID`), and `accepted` (`events.SequenceNumber` from the append), first establish registration. The snippets run inside an error-returning function.

```go
obs := store.Observers()
rows, err := obs.List(ctx)
if err != nil { return err }
found := false
for _, row := range rows {
    if row.ID() == id && row.Sequence() == sequence {
        found = true
        break
    }
}
if !found { return fmt.Errorf("observer not registered in selected scope") }

state, err := obs.Get(ctx, id, sequence)
if err != nil { return err }
if state == nil { return fmt.Errorf("observer no longer found") }
fmt.Printf("type=%d owner=%d state=%d handled count=%d replayable=%t\n",
    state.Type(), state.Owner(), state.RunningState(), state.HandledEventCount(), state.IsReplayable())
for _, ref := range state.EventTypes() {
    fmt.Printf("subscribed event=%s generation=%d\n", ref.ID, ref.Generation)
}
if state.SubscriptionKnown() { fmt.Printf("subscribed=%t\n", state.IsSubscribed()) }
for label, n := range map[string]events.SequenceNumber{
    "last handled": state.LastHandled(), "next expected": state.Next(), "tail": state.Tail(),
} {
    if n.IsActualValue() { fmt.Printf("%s=%d\n", label, n) }
}
if last := state.LastHandled(); accepted.IsActualValue() && last.IsActualValue() {
    fmt.Printf("checkpoint behind write=%t\n", last < accepted)
}
```

`List` does not query live subscriptions; `IsSubscribed()` alone on a list row cannot diagnose disconnection. `Get` reports server subscription, not local worker lifetime. Match **both** type ID and generation to the write. Zero is actual; `Unavailable`, `Max` and `BeforeFirst` are not. An active observer need not be caught up; a checkpoint past the write need not mean this partition succeeded.

On the registering process, `outcome, err := store.WaitForRegistration(ctx)` waits for this store's registration pass. Check `err`, then `outcome.IsSuccess()`; `Failure`, `Artifacts`, `Attempts` and `RetryPending` describe a failed pass. Success means the definitions were sent, not that observers are subscribed or caught up. Cancelling `ctx` ends only this wait.

For webhook **definitions**, `store.Webhooks().GetAll(ctx)` lists the store's definitions, not live namespace subscriptions. Match `Identifier()` and `EventSequence()`; inspect `EventTypes()`, `IsActive()` and `IsReplayable()`. Replay policy is not replay status; don't export `TargetURL()` or `Headers()`.

## Partition evidence

Use the expected observer's opaque `observation.Partition` key, not the source ID unless they coincide. An empty observer ID in `FailedPartitions(ctx, "")` deliberately lists **all** failures in scope; reserve it for cross-observer investigation.

```go
failures, err := obs.FailedPartitions(ctx, id)
if err != nil { return err }
for _, f := range failures {
    if f.Observer() != id || f.Partition() != partition { continue }
    fmt.Printf("record=%s resolved=%t reportedQuarantined=%t\n", f.ID(), f.IsResolved(), f.IsQuarantined())
    for _, a := range f.Attempts() {
        if p := a.Position(); p.IsActualValue() {
            fmt.Printf("position=%d at=%v kind=%d\n", p, a.Occurred(), a.Kind())
        }
    }
}
```

Attempts retain server order. Correlate their times and positions with the write, including earlier failures blocking the partition. `HandlingFailure`, `TimeoutFailure`, `DisconnectedFailure` and `UnknownFailure` distinguish handler error, timeout, disconnect and unspecified cause; preserve unrecognized numeric kinds. Reserve `a.Messages()` and `a.StackTrace()` for private diagnosis. Clearing quarantine does not imply resolution. `IsQuarantined()` returns `false` both when the partition is not quarantined and when the server did not report the flag, so treat `false` as possibly unknown. A returned record is usually unresolved; if `IsResolved()` is true, treat it as resolved. It is usually a failure, but a deferred partition (such as a webhook waiting out its target) can have no attempts or keep earlier ones. Chronicle normally deletes a record once its partition recovers or the observer is fast-forwarded past it; absence means only that the lookup found no match, not recovery. No matching failure is not proof of delivery.

## Append-completion wait

If the writer kept the result of `AppendWithMetadata` (or its many/batch variants), `done, err := result.WaitForCompletion(ctx, store.Observers(), 0)` waits for observers of the appended event types; a zero timeout selects the five-second budget and `observation.InfiniteTimeout` removes it. Read `IsSuccess()`, `TimedOut()`, `Trivial()`, `OutstandingObservers()` and `FailedPartitions()`. Success is also reported when no observer matches, and a trivial result means there was no committed position to wait on; a timeout with no recorded failure is inconclusive. `store.Observers().WaitForCompletion(ctx, completion, timeout)` takes the `result.Completion()` value directly. With only a confirmed accepted write, `completion, err := observation.NewCompletion(store, namespace, sequence, types, positions)` builds that value from its event type references (ID and generation) and actual positions; never build one for an unknown append outcome. The store's observer service must be in the same store and namespace. Never append again to obtain a result.

## Jobs

Use `jobs := store.Jobs()` and `rows, err := jobs.List(ctx)` to discover candidates by `ID()`, `Type()`, `Created()` and `Status()`; check `err` first. For a correlated job UUID:

```go
job, err := jobs.Get(ctx, jobID)
if err != nil { return err }
if job == nil { return fmt.Errorf("job not found in selected scope") }
fmt.Printf("job status=%d progress=%v\n", job.Status(), job.Progress())
steps, err := job.Steps(ctx)
if err != nil { return err }
for _, step := range steps {
    fmt.Printf("step=%s status=%d progress=%v\n", step.ID(), step.Status(), step.Progress())
}
```

`jobs.Steps(ctx, jobID)` reads steps directly. For repeated reads, `h := job.Handle()` retains the scope and identity: `h.Get(ctx)` refreshes the snapshot and `h.Steps(ctx)` reads steps. A missing job is not a completed replay.

To wait for a job outcome, stop, resume or delete a job, or read the kernel's open alert incidents for a failing observer, read [jobs and alerts](go-jobs-and-alerts.md).

## Not supported in this SDK

- Observer running-state transition timestamp: `RunningState()` is a snapshot. Use timestamped operational logs for the transition; an attempt time or job status-change time dates a different event.

## Recover a failed partition

For an authorized partition retry or quarantine clearance, the kernel queues the request. `RetryPartition` reports `observation.RecoveryAccepted`; `ClearPartitionQuarantine` reports `result.Outcome == observation.QuarantineAccepted`. Acceptance means queued, not completed. If the reply is lost or the outcome is ambiguous, do not resubmit through the same or another tool: the request may already be queued. Inspect the same observer, sequence and partition for progress instead.

**Common mistakes:** Don't automatically repeat a mutation after `*observation.OutcomeUnknownError`. `Replay(ctx, id, sequence)` returns a `jobs.Handle` on acceptance, not completion; use `handle.WaitForCompletion(ctx, timeout)`.

# Go: wait on jobs and read alert incidents

Both services come from the scoped store and act on its store and namespace. Names below are illustrative.

## Wait on a job

A command that starts a job (for example a replay) only proves the job was accepted. Wait on the job to learn its outcome:

```go
job, err := store.Jobs().WaitForCompletion(ctx, jobID, 0)
var absent *jobs.AbsentError
var terminal *jobs.TerminalError
switch {
case errors.As(err, &terminal):
    return fmt.Errorf("job ended as %d: %s", terminal.Job.Status(), terminal.Job.Progress().Message)
case errors.As(err, &absent):
    return fmt.Errorf("job %s is gone (seen before: %t); outcome not proven", absent.ID, absent.Seen)
case err != nil:
    return err
}
fmt.Println("completed:", job.Status() == jobs.CompletedSuccessfully)
```

Imports: `errors`, `fmt`, `github.com/cratis/chronicle.go/jobs`. A replay returns a `jobs.Handle`; `handle.WaitForCompletion(ctx, timeout)` is the same wait.

- Timeout `0` means five seconds; `jobs.InfiniteTimeout` removes the SDK deadline. The caller's `ctx` always applies. Waits poll; they do not subscribe.
- `*jobs.AbsentError`: the job is missing. Short successful jobs are cleaned up automatically, and so are deleted ones, so absence proves neither success nor failure.
- `*jobs.TerminalError`: the job ended `Failed`, `CompletedWithFailures` or `Stopped`; `Job` is the real last snapshot.
- An unrecognized status never counts as terminal; `status.Terminal()` reports the known terminal ones.

| Call on `store.Jobs()` | Returns when |
| --- | --- |
| `WaitForCompletion(ctx, id, timeout)` | Status is `CompletedSuccessfully`; otherwise one of the errors above |
| `WaitForTerminalOrAbsent(ctx, id, timeout)` | Any terminal status (job returned) or absence (`nil`, no error) |
| `WaitForProgressCompleted(ctx, id, timeout)` / `WaitForProgressStopped(...)` | The job's progress flag is set; completed progress can include failed steps |
| `WaitFor(ctx, id, timeout, func(jobs.Job) bool)` | Your non-blocking predicate accepts a snapshot |
| `WaitForDeletion(ctx, id, timeout)` | The job is absent (deleted or cleaned up) |
| `WaitForJobs(ctx, typeSubstring, timeout)` | At least one job exists whose type contains the case-sensitive substring; `""` matches any |
| `TryFindJobsOfType(ctx, typeSubstring, timeout)` | As above, but an empty slice instead of an error when the helper's own timeout passes |
| `WaitForNoJobs(ctx, timeout, statuses...)` | No job has any of the listed statuses; none listed means no job at all |

## Read a job

`Job` snapshots expose `ID()`, `Type()`, `Details()`, `Created()`, `Status()`, `Progress()` and `StatusChanges()`. `Progress()` has `TotalSteps`, `SuccessfulSteps`, `FailedSteps`, `StoppedSteps`, `IsCompleted`, `IsStopped` and `Message`. Each status change has `Status()`, `Occurred()`, `ExceptionMessages()` and `ExceptionStackTrace()`; treat the last two as private diagnostics. Steps expose `ID()`, `Type()`, `Name()`, `Status()`, `Progress()` and `StatusChanges()`.

Statuses: `PreparingJob`, `PreparingSteps`, `StartingSteps`, `Running`, `CompletedSuccessfully`, `CompletedWithFailures`, `Stopped`, `Failed`, `Removing`. Step statuses: `StepScheduled`, `StepRunning`, `StepCompletedSuccessfully`, `StepCompletedWithFailure`, `StepStopped`, `StepFailed`, `StepRemoving`.

## Control a job

`store.Jobs().Stop(ctx, id)`, `Resume(ctx, id)` and `Delete(ctx, id)` change a job; use them only on an authorized request. A nil error means the command was acknowledged, not that the job reached the state. Follow with the matching wait (`WaitForProgressStopped`, `WaitForCompletion`, `WaitForDeletion`).

## Read open alert incidents

The kernel raises an incident when an observer keeps failing. `store.Alerts()` reads the open ones:

```go
query := alerts.Query{Observer: "notify-dispatch", MinimumSeverity: alerts.Critical}
for {
    page, err := store.Alerts().GetOpenIncidents(ctx, query)
    if err != nil { return err }
    if page.Readiness != alerts.Ready { return fmt.Errorf("incident view not ready: %d", page.Readiness) }
    for _, incident := range page.Incidents {
        fmt.Printf("%s %s partition=%s attempts=%d\n", incident.ID, incident.Condition,
            incident.Target.Partition, incident.Evidence.AttemptCount)
    }
    if page.Next == nil { break }
    query.After = page.Next
}
```

Import `github.com/cratis/chronicle.go/alerts`.

- **Check `Readiness` on every result.** Only `alerts.Ready` makes an empty page or a nil incident mean "none open"; `CatchingUp` and `Degraded` results can be incomplete.
- `alerts.Query` filters by `Observer`, `Condition` and `MinimumSeverity` (`Warning` includes everything, `Critical` is the highest); `Limit` is the page size, `0` for the kernel default. Leave a field zero to not filter on it.
- `GetOpenIncident(ctx, incidentID)` returns `Lookup{Readiness, Incident}`; `Incident` is nil when not found. `GetOpenIncidentCounts(ctx)` returns `Counts{Readiness, Buckets}`, each bucket a `Namespace`, `Condition`, `Severity` and `Count`.
- An `Incident` has `ID`, `Target` (`Store`, `Namespace`, `Observer`, `EventSequence`, `Partition`), `Condition`, `Severity`, `Evidence`, `RaisedAt` and `LastChangedAt`. `Evidence` has `AttemptCount`, `FirstFailure`, `LastFailure`, `Kind` (`Handling`, `Timeout`, `Disconnected`, `WaitingForHandler`, `UnknownFailure`) and `Message`; keep `Message` out of shared logs.
- There is no incident subscription: `Subscribe` returns an error matching `chronicle.ErrUnsupported`. Poll instead.

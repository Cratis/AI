# Process pages and recover progress

Use `Cratis.Chronicle.Observation` and `Cratis.Chronicle.Reactors`. A bulk sink may accept several sources in one request. Declare each consumed type with `[Observes<T>]` on the method; take `EventBatch` and optionally `BatchContext`. Return `void` or `Task`, not per-entry results.

```csharp
[BatchSize(MaxEvents = 64, MaxBytes = 262144)]
public class DispatchIndex(IIndexSink sink) : IReactor
{
    [Observes<ParcelDispatched>]
    public async Task Index(EventBatch entries, BatchContext page)
    {
        var response = await sink.Write(entries, page.CancellationToken);
        foreach (var failure in response.Failures)
            entries.Fail(failure.Context, failure.Exception);
        foreach (var delay in response.Delays)
            entries.Defer(delay.Context, delay.RetryAfter);
    }
}
```

Each entry pairs `Event` with `Context`. `entries.Partitions` covers the filtered entries. `page` describes the **whole** page: `ObserverId`, `EventStore`, `Namespace`, `EventSequenceId`, `Partitions`, `EventCount`, `FirstSequenceNumber`, `LastSequenceNumber`, `Origin`, `IsReplay`, `Deadline` and `CancellationToken`. Use origin to distinguish live, catch-up, retry and replay. A partition overload (e.g. `entries.Fail(sourceId, exception)` or `entries.Defer(sourceId, TimeSpan.FromSeconds(5))`) restarts at its first entry; use context to retain earlier progress. Without kernel support a deferral becomes a failure. Throwing fails all participating partitions. Don't assume order across methods; retries may repeat previously successful work. A type cannot belong to two batch methods or both batch and per-event handling.

`MaxEvents` defaults to 500 with batch methods, 100 otherwise. `MaxBytes` limits UTF-8 JSON content size (kernel maximum by default); one oversized event travels alone. `MaxDelayMilliseconds` is accepted but does not delay live delivery. The kernel caps declared bounds with `observers.maxEventsPerPage` (default 1000) and `observers.maxBytesPerSubscriberCall` (default 4 MiB), and catch-up, replay and retry pages never exceed `observers.maxEventsPerSubscriberCall` (default 100) unless the operator raises it (`cratis-chronicle-deploy-kernel`). Page bounds split a delivery, but all its pages share the kernel's subscriber timeout: when partitions fail with kind `Timeout`, reduce the work per call with `observers.maxEventsPerSubscriberCall`, not with page bounds alone. Bound parallel partitions with `options.Reactors.MaxConcurrentPartitions = 4`, or without a code change through the configuration key `Cratis:Chronicle:Reactors:MaxConcurrentPartitions` that `AddCratisChronicle` binds. The default is the smaller of processor count and eight; values below 1 are refused, and 1 handles one partition at a time. Preserve order within a partition, not across partitions.

## Wait and repair

```csharp
var reactors = eventStore.Reactors;
var handler = await reactors.WaitForHandlerById("carrier-notice");
await handler.WaitTillSubscribed(TimeSpan.FromSeconds(10));
// After appending the test fact:
await handler.WaitTillReachesEventSequenceNumber(position, TimeSpan.FromSeconds(10));
```

`GetHandlerFor<CarrierNotice>()`, `GetHandlerFor(type)` and `GetHandlerById(id)` require a known registration. On its handler use `WaitForState` / `WaitForStateAndGetState` for a specified running state, `WaitTillActive` / `WaitTillActiveAndGetState` for active processing and `WaitForThereToBeFailedPartitions` when testing failure. Supply bounded timeouts. `IReactors` also offers generic waits for state, active, subscribed, position and failures.

Use `GetStateFor<CarrierNotice>()` and `GetFailedPartitionsFor<CarrierNotice>()` (or pass `Type`) on the owning store and namespace. Fix the cause, then `await reactors.RetryFailedPartitionFor<CarrierNotice>(partition)` and inspect the outcome. For quarantined work `ClearFailedPartitionQuarantineFor<CarrierNotice>(partition, retryImmediately: false)` clears without an immediate retry, and automatic retries then resume on the normal retry schedule; the default also requests an immediate retry. `Replay<CarrierNotice>()`, `Replay(type)` or `Replay(id)` schedules a job and returns its ID. `FastForward<CarrierNotice>()` or `FastForward(id)` returns a result; inspect it. This abandons pending work and is not failure repair.

## When the input is a view change

Implement `IReadModelReactor` instead: e.g. `public Task Modified(DepotSummary model) => cache.Replace(model);`. Choose `Added`, `Modified`, or `Removed`; first parameter selects the model. Apply `[Materialized]` to the reactor for materialized change detection. Delivery is best-effort: handler failures are logged and not retried, dispatches can run concurrently with no completion order, a reconnect can deliver a change again, and a `[Materialized]` reactor reports every existing instance as `Added` on its first snapshot after each start. For once-only external effects, observe the domain event with an `IReactor` instead.

**Not supported in this SDK:** a per-event activation switch — dispatch can reuse the scoped reactor across page entries; keep event-local state in method locals. Also unsupported: per-entry returned effects from explicit batch methods — use typed single-event handlers or perform idempotent bulk work and settle the batch. A stream-ID input filter is not provided by `[EventStreamId]`; use supported input filters or inspect the event context. No live page-fill timer: flush on the page received rather than waiting for a full batch.

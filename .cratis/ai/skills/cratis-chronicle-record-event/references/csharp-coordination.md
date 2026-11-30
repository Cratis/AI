# Coordinate C# writes

## Scope causation around a direct append

In a configured ASP.NET Core host inject `ICausationManager` (`Cratis.Chronicle.Auditing`). The ordinary append uses its ambient chain; dispose the scope to restore the previous chain.

```csharp
using (causationManager.BeginScope("packing", new System.Collections.Generic.Dictionary<string, string> { ["step"] = "confirm" }))
{
    var result = await eventLog.Append(shipmentId, new ShipmentPacked(3));
    if (!result.IsSuccess) return;
}
```

## Classify or enrich

```csharp
[EventType, Tag("dispatch", "audit")] // TagsAttribute is equivalent
public record ParcelAssigned([property: Audience] string Region);

using var scope = EventTags.Scope("channel", "counter");
var result = await eventLog.AppendWithNamedTags(parcelId, assigned,
    [new NamedTag("service", "express")], tags: ["priority"]);
```

Named tags are additive exact pairs, not replacements for plain `tags`. Use `AppendManyWithNamedTags` for a common batch label or `EventForEventSourceId.NamedTags` / `Tags` per entry. A type-level `[Audience]` requires an audience; `using var audience = EventTags.Audience(region);` supplies it for the operation. Do not use audience selection as authorization.

Discoverable enrichers can receive dependencies. Add tags synchronously without mutating payloads; to change serialized content instead, provide additional event information:

```csharp
public class WriterTags : IEventTagEnricher
{
    public IEnumerable<NamedTag> GetTags(EventTagContext context) => [new NamedTag("writer", "dispatch")];
}
public class WriterInformation : ICanProvideAdditionalEventInformation
{
    public Task ProvideFor(System.Text.Json.Nodes.JsonObject payload)
    {
        payload["originSystem"] = "dispatch";
        return Task.CompletedTask;
    }
}
```

## Build, retry or verify

```csharp
using Cratis.Chronicle.Auditing;
using Cratis.Chronicle.EventSequences.Operations;

var cause = new Causation(System.DateTimeOffset.UtcNow, "packing",
    new System.Collections.Generic.Dictionary<string, string> { ["step"] = "confirm" });
var operations = eventLog.ForEventSourceId(parcelId, source => source.Append(assigned))
    .ForEventSourceId(depotId, source => source.WithConcurrencyScope(depotScope).Append(spaceReleased))
    .WithCausation(cause);
var entries = operations.GetEventsToAppend(); // GetAppendedEvents() for payloads only
var batch = await operations.Perform();      // Clear() instead to discard pending membership
```

For a replayable operation, persist a nonempty `IdempotencyKey` (up to 512 characters). If `SupportsIdempotentAppends` is false, don't downgrade silently. On retry reuse the same route, key and content; for `AppendManyOnce(source, events, key)` preserve order because keys derive from indexes. Mixed-source `AppendMany` takes `IdempotencyKey` on each entry; unkeyed entries are not deduplicated. `AppendOnceWithNamedTags` and `AppendManyOnceWithNamedTags` take the tags after the key.

```csharp
var once = await eventLog.AppendOnce(parcelId, assigned, new IdempotencyKey(operationId));
if (once.HasIdempotencyConflicts || !once.IsSuccess) return; // inspect Reasons in IdempotencyConflicts / errors
var outcome = once.Outcome; // Appended, AlreadyAppended, AlreadyAppendedAfterErasure
```

A content, generation or unverifiable conflict is not a successful replay. Do not mint a replacement key. One keyed refusal is transient by design: an entry in `Errors` whose text starts with `IdempotencyKeyUnsettled` means another append with the same key was still in progress, or the key protecting its values changed during the append. Nothing was written and `IsRetryable` stays false, so detect it by that prefix and retry a bounded number of times with the same key, route and content; surface it if it persists. To serialize once, `var snapshot = await eventLog.Prepare(assigned);` then `await eventLog.AppendPrepared(parcelId, snapshot)` on the same sequence, or `AppendPreparedThroughEventSource(typeof(Shipment), shipmentId, snapshot, eventStream: "Packing")`. `await eventLog.VerifyContent(position, snapshot, parcelId)` yields `Equal`, `Different` or `Unavailable`; do not turn unavailable evidence into permission to retry.

## Stage and complete

```csharp
using var unit = store.UnitOfWorkManager.Begin(CorrelationId.New());
await eventLog.Transactional.Append(parcelId, assigned);
await eventLog.Transactional.AppendMany(depotId, depotEvents);
await unit.Commit(); // or await unit.Rollback() before completion
if (!unit.IsSuccess) return; // inspect GetConstraintViolations(), GetConcurrencyViolations(), GetAppendErrors()
```

Staging is not storage. `Transactional.AppendWithNamedTags` and `AppendManyWithNamedTags` retain batch labels. Ordinary `eventLog.Append` is not rolled back. Do not start or commit a second unit when the host owns one.

With Chronicle ASP.NET Core unit-of-work middleware enabled, use `app.MapPost("/parcels", handler).WithUnitOfWork()` to commit before the minimal API result is returned. For MVC/Razor Pages set `ChronicleAspNetCoreOptions.UnitOfWork.ReportFailuresBeforeResponseStarts` to true (default false). For custom result handling, obtain `IUnitOfWorkCompletionFeature` from `HttpContext.Features`, await `CommitAsync()` before starting the response and inspect the returned unit. Require the feature if persistence is promised.

## Observe the outcome

`using var subscription = eventLog.AppendOperations.Subscribe(observer);` takes an observer of batches of `AppendedEventWithResult` for local instrumentation. For durable handling use a reactor. After acceptance, with `Cratis.Chronicle.Observation`, `var wait = await result.WaitForCompletion(TimeSpan.FromSeconds(5));` checks observer progress. On `!wait.IsSuccess` inspect `TimedOut`, `OutstandingObservers` and `FailedPartitions`; don't append again.

# Prove a C# append contract with EventScenario

Names are illustrative; the application's own domain language replaces them.

## Append and assert

`EventScenario` (namespace `Cratis.Chronicle.Testing.EventSequences`) checks what the event log accepts: constraints, concurrency and the resulting sequence. Seed the competing fact in `Given`, append through `When`, and keep the returned `AppendResult`. A completed task does not mean the append was accepted.

```csharp
using var scenario = new EventScenario();
await scenario.Given.ForEventSource(existing).Events(new CarrierRegistered("Aster"));

var result = await scenario.When.ForEventSource(other).Events(new CarrierRegistered("Aster"));

result.ShouldHaveConstraintViolationFor("UniqueCarrierName");
```

- Assert the specific channel: `ShouldHaveConstraintViolationFor(name)`, `ShouldHaveConcurrencyViolations()` or `ShouldHaveErrors()`. `ShouldBeFailed()` alone accepts any of them.
- `When...Events(a, b)` appends one event at a time and stops at the first rejection. It **does not roll back the events already accepted**. To prove an atomic batch, call `AppendMany` on `scenario.EventLog` and assert its result.
- Assertions on `scenario.EventLog`, such as `ShouldHaveTailSequenceNumber(...)` and `ShouldHaveAppendedEvent<T>(...)`, return `Task`. Await them.

## Members

| Member | Use |
| --- | --- |
| `new EventScenario()` | Event log of an isolated in-memory store with the application's discovered artifacts and constraints |
| `new EventScenario(constraintProvider)` | Supply constraints explicitly through an `ICanProvideConstraints` |
| `new EventScenario(defaults)` | Share explicit artifacts, services or a clock through a `Defaults` instance |
| `new EventScenario(eventSequenceId, eventStoreName, namespaceName)` | Target another event sequence, store name or namespace; overloads add `defaults` first or a constraint provider last |
| `Given.ForEventSource(id).Events(...)` | Seed history; awaited. A seeded event the log refuses throws `GivenEventAppendFailed` naming the violations, so a spec never runs against history it did not receive |
| `When.ForEventSource(id).Events(first, ...)` | The act; returns `AppendResult` |
| `EventLog` / `EventSequence` | The real client API over the in-memory store, for `Append`, `AppendMany`, `HasEventsFor` and the assertions below |
| `ReadModels` | Read models materialized from the scenario's events |
| `Time` | The scenario clock, a `ScenarioTime` |
| `Dispose()` | Release the scenario; use `using` or `Destroy` |

## Append-result assertions

| Assertion | Passes when |
| --- | --- |
| `ShouldBeSuccessful()` / `ShouldBeFailed()` | The append succeeded / failed for any reason |
| `ShouldHaveConstraintViolations()` / `ShouldNotHaveConstraintViolations()` | Any / no constraint was violated |
| `ShouldHaveConstraintViolationFor(name)` | That named constraint was violated (`ShouldHaveConstraintViolation(name)` is the same check) |
| `ShouldHaveConcurrencyViolations()` / `ShouldNotHaveConcurrencyViolations()` | A / no concurrency scope conflicted |
| `ShouldHaveErrors()` / `ShouldNotHaveErrors()` | The result carries / lacks errors |

## Event-sequence assertions

All return `Task`; await them. An unawaited one is compile error `CHR0039`.

| Assertion on `scenario.EventLog` | Passes when |
| --- | --- |
| `ShouldHaveTailSequenceNumber(expected)` | The last sequence number equals `expected`; numbering starts at 0 |
| `ShouldHaveAppendedEvent<TEvent>()` | Some event of that type exists |
| `ShouldHaveAppendedEvent<TEvent>(eventSourceId)` | One exists for that source |
| `ShouldHaveAppendedEvent<TEvent>(sequenceNumber)` | The event at that position is a `TEvent` |
| Each of the three with a trailing `Action<TEvent>` or `Func<TEvent, bool>` | The found event also passes the validator's assertions or the predicate |
| `ShouldHaveAppendedEvent<TEvent>(sequenceNumber, eventSourceId, validatorOrPredicate)` | Position, source and content all match |

Prefer the source-scoped forms: an event on the wrong source is the defect a type-only check hides.

## Control time and artifacts

- `scenario.Time.Advance(duration)` and `scenario.Time.AdvanceTo(instant)` move the scenario clock forward; `Now` reads it. It starts at 2026-01-01T00:00:00Z, never moves backward (a negative duration or an earlier instant throws `ScenarioTimeCannotMoveBackwards`), and supplies the default occurrence time of appended events and the timestamps of effect receipts. Advancing it never delivers work or fires timers.
- `new Defaults(artifacts, serviceProvider, options, time)` builds explicit defaults: `artifacts` is an `IClientArtifactsProvider`, for which `InMemoryClientArtifactsProvider` lets a spec list exactly the `EventTypes`, `Projections`, `ModelBoundProjections`, `Reducers`, `Reactors`, `UniqueConstraints` and other artifact types in play. Use it when discovery over the loaded assemblies picks up artifacts the spec must not see, or when several scenarios share one clock. `Defaults.Instance` is the discovered default. A scenario that needs the schema of an event type or generation missing from those artifacts fails with `EventSchemaNotDiscovered`; add that type and generation to the provider.
- `RoundDownTicks()` on `DateTimeOffset`, `DateTime` and `TimeOnly` trims a value to the precision a stored event keeps, so an expected timestamp compares equal after a round trip.

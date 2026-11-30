# Prove a C# projected or reduced row with ReadModelScenario

Names are illustrative; the application's own domain language replaces them.

## Run the application's definition

`ReadModelScenario<TReadModel>` (namespace `Cratis.Chronicle.Testing.ReadModels`) runs the application's discovered projection or reducer for that model.

- **Route events as production does.** `Given.ForEventSource(id).Events(...)` uses the source alone; add `.OnStream(...)` or `.WithTags(...)` when the model depends on them. A one-source happy path can conceal a broken join or key.
- **Read the result by key.** `scenario.Instance` is the single materialized instance and throws when there are several; use `scenario.InstanceForEventSourceId(id)` or `scenario.Instances` then. `ShouldPartiallyMatchReadModel(id, new { Status = "Held" })` recursively checks only the listed public properties at that key, `ShouldExactlyMatchReadModel(id, expected)` the complete public property set, and `ShouldHaveNoReadModel(id)` absence.
- **Several sources feed one model.** `CollectEventsFor(id, events)` accumulates events per source and they are processed together on the next read, which a model with children from other streams needs; `await ProcessEventsFor(id, events)` feeds them through at once.
- **Start from existing state when that is the premise.** `await scenario.Given.ForEventSource(id).ReadModel(existing)` seeds an instance; later events fold on top of it. `Given.ForKey(...)` seeds a composite key. Seeding the same key twice throws `ReadModelAlreadySeeded`.
- **Reuse real envelopes.** `ProcessAppendedEvents(events)` applies `AppendedEvent` values captured elsewhere with their original context.
- **Do not replace the definition under test.** `WithProjection(builder => ...)` overrides discovery, including a discovered reducer, so the spec then proves the inline recipe instead of the application's. Use it only for a model with no definition of its own. A missing or ambiguous definition is a failure to fix, not a reason to substitute one.
- **Catch a silent drop.** `WithStrictEventSubscription()` makes a seeded event the model does not subscribe to throw instead of being ignored.

Cover these cases once each where they are meaningful, asserting concrete values and absence:

| Case | Assert |
| --- | --- |
| No events | No instance exists |
| Create | The instance has the key and every mapped value |
| Update | Every field mapped by that event changed as intended, and unrelated values kept theirs |
| Sibling | A second source's instance is untouched |
| Remove | Each removal path deletes the addressed instance or child and leaves other keys untouched |
| Clear | Each clearing path takes a previously populated value to its intended cleared value without deleting the instance or clearing unrelated fields |
| Recreate | A later create after removal yields a fresh instance |
| Child join | Update and remove the addressed child by its key; assert the matching siblings keep their keys and values. |

Compare every mapped field against a distinguishing input; default values alone can hide a broken mapping. Use an exact match when the full instance is the contract, or assert the mapped fields explicitly. Exercise each distinct removal or clearing event from populated state so a missing mapping cannot pass. Share an event sequence per read model; add a class when a removal, clearing path or different key needs its own sequence, not for every field.

## Members

| Member | Use |
| --- | --- |
| `new ReadModelScenario<T>()` | Run the discovered projection or reducer for `T` |
| `new ReadModelScenario<T>(initialState)` | Fold events on top of an initial instance; overloads add an `IServiceProvider` or a `Defaults` |
| `Services` | Register what a reducer's dependencies need, before the first event |
| `Given.ForEventSource(id)` | Start seeding for a source; then `.OnStream(eventSourceType, eventStreamType, eventStreamId)`, `.WithTags(...)`, `.Events(...)` or `.ReadModel(existing)` |
| `Given.ForKey(keyParts).ReadModel(existing)` | Seed an instance under a composite key given as named parts |
| `Instance` | The single instance; `null` when none, throws when several |
| `Instances` | All instances by event source id |
| `InstanceForEventSourceId(id)` / `InstanceForKey(keyParts)` | One instance, or `null` |
| `ReadModels` | The seeded and materialized models through the client's read-model API |
| `ShouldPartiallyMatchReadModel(id, expected)` / `ShouldExactlyMatchReadModel(id, expected)` / `ShouldHaveNoReadModel(id)` | Listed properties match / every public property matches / nothing exists at that key |
| `CollectEventsFor(id, events)` / `await ProcessEventsFor(id, events)` | Accumulate events for a source until the next read / feed them now |
| `CollectReadModelFor(id, instance)` | Seed the fold for that key and expose it through `ReadModels`; a model with no projection or reducer is only registered for keyed lookups |
| `ProcessAppendedEvents(events)` | Apply captured `AppendedEvent` envelopes with their context |
| `ClientArtifactsProvider` | The artifacts the scenario discovered |
| `WithStrictEventSubscription()` | A seeded event the model does not handle throws |
| `WithStrictFidelity()` | A model that depends on a behavior the in-process harness substitutes fails instead of passing on an approximation |
| `Substitutions` | The substituted layers this model's shape reaches, each with `Layer`, `Shape` and `Consequence`; readable before seeding |
| `WithProjection(builder => ...)` | Inline definition for a model with none of its own |
| `Dispose()` | Release the scenario |

A green scenario proves the mapping in process. When `Substitutions` is not empty, the listed behavior is only proven against a running store (see Running kernel and HTTP host).

## ProjectionSlice

`ProjectionSlice<TReadModel>` (namespace `Cratis.Chronicle.Testing.Slices`) is the given/run/then shape over the same engine: `new ProjectionSlice<T>()` (or with `Defaults`), `.GivenEvents(id, events)` per source, `await Run()`, then chain `Then.ShouldPartiallyMatchReadModel(id, expected)`, `.ShouldExactlyMatchReadModel(id, expected)`, `.ShouldHaveNoReadModel(id)` or `.Should(scenario => ...)`. `Scenario` exposes the underlying `ReadModelScenario<T>` for routing, seeded state or strictness. Choose it when the spec reads as "given these events, then this row"; use the scenario directly for streams, tags or seeded state.

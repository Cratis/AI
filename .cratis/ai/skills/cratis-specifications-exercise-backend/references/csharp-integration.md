# Prove C# discovery, persistence or delivery against a running store

## Contents

- Choose proof per artifact
- Set up the fixture
- Fixture and context members
- Wait for the store
- Through the HTTP host

Names are illustrative; the application's own domain language replaces them.

## Choose proof per artifact

| Artifact | What to exercise | What must be distinct |
| --- | --- | --- |
| Command | Call a consequential decision directly; exercise the real command pipeline once for the accepted path. | One refused path per applicable pre-handler gate: authorization, validation and a refusing `Provide()`. Assert the specific reason and no append (see Command result assertions). |
| Constraint | Run the actual constraint in `EventScenario`. | Pair the violating input with the nearest non-violation; assert that the second case actually appends. |
| Projection with a child join | Run the real definition in `ReadModelScenario<TReadModel>`. | Exercise the join with matching siblings and assert child-key isolation, not just a different root. |

Append contracts belong in an event scenario, projected rows in a read-model scenario and reactor effects in a reactor scenario (see those sections). Use a running store only for what those cannot show.

## Set up the fixture

Use the fixtures from `Cratis.Chronicle.XUnit.Integration.v3` for xUnit v3 (`Cratis.Chronicle.XUnit.Integration` for xUnit v2). Reference exactly one of them; the two must not be referenced together. The fixtures are not in `Cratis.Chronicle.Testing`.

- `ChronicleInProcessFixture` hosts the kernel in the test process with MongoDB in a container. Start with it.
- `ChronicleOutOfProcessFixture` runs the kernel in a separate container. Use it when the promise depends on the kernel being a separate process.
- Register a consumer-owned xUnit collection: for an in-process suite, define `ChronicleCollection : ICollectionFixture<ChronicleInProcessFixture>` with `[CollectionDefinition(Name)]`, where `Name` is a constant unique to the collection. Put `[Collection(ChronicleCollection.Name)]` on the spec class. If using a custom fixture, register that type instead.
- `UsesPerContextMongoDBHost` defaults to `false`. Override it on the in-process fixture when a context needs a fresh host and unique database prefix. The default storage configuration applies the prefix. If the client fixture overrides `GetStorageConfigurator`, pass its `DatabaseNamePrefix` to `WithMongoDB` as `databaseNamePrefix` so contexts do not share storage. One host per context adds startup cost; the switch does not isolate out-of-process or remote kernels.

Derive the context from the integration `Specification<TFixture>(fixture)`, override `EventTypes` and `Reactors` to name what the context registers, and capture appends around the act:

```csharp
async Task Because()
{
    await EventStore.Reactors.GetHandlerFor<PickupReactor>().WaitTillActive();

    _appends = StartCollectingAppends();
    await EventStore.EventLog.Append(_parcelId, new ParcelHeld("depot-4"));
    await _appends.WaitForCount(2);
}

void Destroy() => _appends?.Dispose();
```

- Call `StartCollectingAppends()` immediately before the act, so earlier events are not captured, and dispose the collection.
- `WaitForCount(count[, timeout])` waits for the follow-up appends and throws `TimeoutException` after the default timeout. Wait on it, on `WaitForCompletion()` or on a wait below, never on a delay.
- Assert a collected append with `ShouldHaveEvent<PickupScheduled>(e => e.Depot.ShouldEqual("depot-4"))` and `ShouldBeSuccessful()`.
- To act through the application's HTTP surface, call `await client.ExecuteCommand(route, command)` on the fixture's `HttpClient` and assert the returned `CommandResult`.

When the repository keeps specs inside the application assembly, follow its convention of wrapping them in `#if DEBUG` so release builds exclude them. A dedicated spec project needs no wrapper.

## Fixture and context members

| Member | Use |
| --- | --- |
| `Specification<TFixture>(fixture)` | Context base hosting the application's client in process |
| `Specification<TFixture, TFactory, TStartup>(fixture)` | Context base that hosts the application through its own web application factory and startup |
| `Given<TSetup>` with `Context` | Share one initialized context class across spec classes as an xUnit class fixture |
| `AutoDiscoverArtifacts` | `true` by default; override to `false` and list artifacts explicitly |
| `EventTypes`, `EventSources`, `EventTypeMigrators`, `EventSeeders` | Override to name the event artifacts this context registers |
| `Projections`, `ModelBoundProjections`, `Reducers` | Read-model artifacts |
| `Reactors`, `ReadModelReactors`, `ReactorMiddlewares` | Reaction artifacts |
| `ConstraintTypes`, `UniqueConstraints`, `UniqueEventTypeConstraints`, `RemoveConstraintEventTypes` | Constraint artifacts |
| `ComplianceForTypesProviders`, `ComplianceForPropertiesProviders`, `AdditionalEventInformationProviders` | Compliance and metadata providers |
| `EventStore`, `ChronicleClient`, `Services` | The connected client and the host's services |
| `EventStoreDatabase`, `EventStoreForNamespaceDatabase`, `ReadModelsDatabase` | Direct database access to assert what was persisted |
| `StartCollectingAppends()` | Returns a collection with `All`, `Last`, `WaitForCount(count, timeout)` and `Dispose()` |
| `CreateClient()` | An `HttpClient` against the hosted application; overloads take client options and a handler |

Collected appends accept the append-result assertions of an event scenario, plus `ShouldHaveEvent<T>(e => ...)` and `ShouldBeForEventSource(id)`.

The in-process fixture's MongoDB image can be replaced with the `CHRONICLE_MONGODB_IMAGE` environment variable. Derive from `ChronicleOutOfProcessFixture` and override `ConfigureImage` to change the kernel container.

## Wait for the store

Use `await appendResult.WaitForCompletion()` from `Cratis.Chronicle.Observation` after checking that the append succeeded. It waits for the observers affected by the appended event types, not every observer in the store. Require `IsSuccess` and `!TimedOut` on the completion result; use `FailedPartitions` and `OutstandingObservers` to diagnose a failure. A deadline returns an unsuccessful result with `TimedOut`, rather than throwing. An append that never reached the log can complete trivially, and an in-process append that reached the log without an observer surface throws `CannotWaitForObserverCompletion`. Neither proves delivery.

The append wait and SDK observer waits below accept a `timeout`; the default is five seconds, overridden by `CHRONICLE_TEST_TIMEOUT_SECONDS`, and unlimited with a debugger attached. Fixture and handler waits are separate APIs, not append completion results: for example, `WaitForCount` throws `TimeoutException` when its deadline expires.

| Wait | Use |
| --- | --- |
| `await handler.WaitTillActive()` / `WaitTillActiveAndGetState()` | A projection, reducer or reactor handler is active, before the act |
| `await handler.WaitTillSubscribed()` | The handler is subscribed |
| `await handler.WaitTillReachesEventSequenceNumber(number)` | The handler has processed up to that position |
| `await handler.WaitForState(runningState)` / `WaitForStateAndGetState(runningState)` | The observer reaches that `ObserverRunningState` |
| `await handler.WaitForThereToBeFailedPartitions()` | A failure is the expected outcome; returns the failed partitions |
| `await EventStore.Reactors.WaitForHandlerById(reactorId)` | A reactor declared without a class is registered |
| `await EventStore.WaitForRegistration()` | The client's artifacts are registered with the kernel |
| `await jobs.WaitForJobsToDrainSuccessfully()`, `WaitForThereToBeJobs()`, `WaitForThereToBeNoJobs()`, `WaitTillJobProgressCompleted(jobId)` | A replay or other kernel job has run |

## Through the HTTP host

Extensions on the `HttpClient` from `CreateClient()`:

| Call | Returns |
| --- | --- |
| `ExecuteCommand(route, command)` | `CommandResult<object>` |
| `ExecuteCommand<TCommand, TResult>(route, command)` | `CommandResult<TResult>` |
| `Post(route, body)` | The raw `HttpResponseMessage` |
| `ExecuteQuery<TData>(route)` | `QueryResult` |
| `DoQuery(route)` | The raw `HttpResponseMessage` |
| `Observe<T>(route)` | An `ISubject<T>` over the observable query |

This is the place to prove JSON binding and transport, which a scenario's typed arguments skip.

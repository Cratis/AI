# Exercise the backend in Go

## Contents

- Setup
- Command scenario
- Caller, tenant, correlation and clock
- Command result assertions
- Validators and decisions without the pipeline
- Query scenario
- Observable query scenario
- Event scenario
- In-memory event store
- Read-model scenario
- Reactor scenario
- Fidelity and the running kernel
- Not supported in this SDK

Go specs are ordinary `go test` functions (`func TestX(t *testing.T)`), with no assertion library. Two test kits exist: `github.com/cratis/arc.go/arctest` runs real Arc command and query pipelines in-process, and `github.com/cratis/chronicle.go/chronicletest` runs event, read-model and reactor scenarios. Name each test after the behaviour (`TestRegisteringAParcelWithoutRecipientIsRejected`), keep one behaviour per test, and use `t.Run` for parameterised cases. Names below such as `RegisterParcel` and `ParcelRegistered` are illustrative.

## Setup

Arc scenarios take a normal `*arc.Builder`. Register exactly what production registers, with test doubles injected through handler closures or providers, then hand the builder to `arctest.New`:

```go
func newApp(t *testing.T, store parcelStore) *arctest.Scenario {
    t.Helper()
    builder, err := arc.NewBuilder(arc.Options{})
    if err != nil {
        t.Fatal(err)
    }
    if err := commands.Register(builder, commands.Handle(func(c RegisterParcel, ctx context.Context) (string, error) {
        return store.Add(ctx, c.Recipient)
    })); err != nil {
        t.Fatal(err)
    }
    return arctest.New(t, builder)
}
```

- `arctest.New(t, builder)` builds and starts the app, fails the test on configuration errors and registers shutdown with `t.Cleanup`. It seals the builder: configure every service, validator, policy and option first.
- `arctest.NewScenario(ctx, builder)` does the same without a `testing.TB`; you own `scenario.Close(ctx)`. After `Close`, operations fail with `arc.ErrStopped`.
- No HTTP listener opens. HTTP binding, authentication middleware and SSE/WebSocket transports are not exercised; cover them with HTTP contract tests.
- Chronicle scenarios take the same `*chronicle.Registry` production builds (`chronicle.NewRegistry()`, `chronicle.RegisterEvent[T]`, `RegisterReadModel[M]`, `RegisterReducer`, `RegisterReactor`, `AddProjection`). Share one registration function between production and tests; there is no global discovery.

## Command scenario

```go
func TestRegisteringAParcelReturnsItsID(t *testing.T) {
    command := arctest.NewCommand[RegisterParcel, string](newApp(t, &fakeStore{nextID: "p-1"}))
    result, err := command.Execute(t.Context(), RegisterParcel{Recipient: "Dock 4"})
    if id := arctest.RequireResponse(t, result, err); id != "p-1" {
        t.Fatalf("id = %q", id)
    }
}
```

- `arctest.NewCommand[C, R](scenario)` selects the registered command `C`; `R` is the expected response type. Use `commands.NoResponse` for commands without a response.
- `Execute(ctx, value)` runs authorization, validation, preparation, handling and completion synchronously and returns `(commands.Result[R], error)`. Typed values go straight in; JSON binding does not run.
- `Validate(ctx, value)` runs authorization and validation only (no provide, handle, effects or transaction) and returns `commands.Result[commands.NoResponse]`.
- Pipeline errors are not turned into test failures. Inspect `err` with `errors.Is`/`errors.As`.
- Dependencies: pass a fake into the handler closure (as above) or into `commands.WithProvide`. That is how you pin a read model, a lookup or a generated value. No separate pinning API exists.

## Caller, tenant, correlation and clock

All ambient metadata travels on `ctx`:

```go
ctx, err := execution.NewContext(t.Context(), execution.Metadata{
    Principal: identity.System("Dispatcher"),
    Tenant:    tenancy.Default(),
})
```

- `execution.NewContext` installs principal, tenant, correlation and receipt together, generating a missing correlation ID. The single-value forms are `identity.WithPrincipal`, `tenancy.WithTenant` and `correlation.WithID`.
- `identity.System(roles...)` is an authenticated actor with roles. `identity.NewPrincipal(identity.PrincipalData{ID, Name, AuthenticationType, Roles, Claims})` gives full control. An empty `AuthenticationType` means unauthenticated.
- A correlation ID already on `ctx` is reused and shows up in `result.Details().CorrelationID`.
- Fix the clock on the builder: `arc.Options{Clock: func() time.Time { return fixed }}`. The pipeline stamps the command's received-at time from this clock, so a `ReceivedAt` placed on `ctx` is replaced.
- With `arc.Options{RequireTenant: true}`, a missing tenant produces an unauthorized result.

## Command result assertions

| Need | Go |
| --- | --- |
| Success | `arctest.RequireSuccess(t, result, err)`: fails on a pipeline error or an unsuccessful result |
| Response present / absent | `arctest.RequireResponse(t, result, err)` returns it; `arctest.RequireNoResponse(t, result, err)` |
| Validation failed | `arctest.RequireValidationErrors(t, result.Details().ValidationResults)` |
| Exact reason | `arctest.RequireValidationReason(t, findings, validation.ConstraintViolation)` |
| Member / severity | Read `finding.Members`, `finding.Severity` (`validation.Unknown`, `Information`, `Warning`, `Error`), `finding.ReasonDetail` |
| Unauthorized | `arctest.RequireUnauthorized(t, result)`; reason in `result.Details().AuthorizationFailureReason` |
| Exception | `result.HasExceptions()`, then `errors.Is(err, ErrX)` on the returned error |
| Completion | `result.Completion()`; `result.OperationOutcomes()`, `result.Recovery()` for operations |

Reasons are `validation.Rule` (the default when empty), `ValidatorFailed`, `DependencyUnavailable`, `MalformedRequest`, `ConstraintViolation` and `ConcurrencyViolation`. Assert reasons and members, never message text.

Gotchas:

- `RequireValidationErrors` refuses findings that are only `DependencyUnavailable`, so a missing test dependency cannot make a rule test pass. To expect that case, assert the reason explicitly.
- Validation findings and authorization denials come back with `err == nil`. A handler that returns `validation.Reject(findings...)` produces findings **and** an `err` that matches `errors.Is(err, validation.ErrRejected)`. Any other handler error is returned joined and marks the result with exceptions.
- Exception messages are redacted unless the builder sets `ExposeExceptionDetails: true`. Assert on the error identity, not on `ExceptionMessages`.
- `IsSuccess()` is `IsAuthorized() && IsValid() && !HasExceptions()`, and `IsValid()` is false for any retained finding, warnings included.

## Validators and decisions without the pipeline

A validator is a value with `Validate(ctx, T) ([]validation.Result, error)`, either `validation.ValidatorFunc[T]` or your own type. Call it directly, then assert with `arctest.RequireValidationReason(t, findings, reason)`. Do the same for decision logic: keep it a pure function (`decide(command, state) ([]any, error)`) that the handler wraps, and test that function directly. Use the pipeline scenario once to prove the wiring (`WithValidator`, `validate:"required"` tags, `authorize:"roles=Dispatcher"` on the blank `_ struct{}` field).

## Query scenario

```go
query := arctest.NewQuery[[]Parcel](app, "Parcel.Pending")
result, err := query.Perform(t.Context(), queries.RequestFor(PendingArgs{Depot: "north"}, queries.Parameters{
    Paging: queries.Paging{Page: 0, Size: 10, IsPaged: true},
}))
parcels := arctest.RequireData(t, result, err)
```

- The name is the fully qualified query name: `<Namespace>.<ReadModel>.<Query>`, or `<ReadModel>.<Query>` when `arc.Options.Namespace` is empty. An unknown name fails on `Perform`.
- `queries.Request{}` means no arguments. `queries.RequestFor(args, params)` passes typed arguments. A request built by a request reader tests argument conversion without HTTP.
- Paging is zero-based. Read `result.Details().Paging` (`Page`, `Size`, `TotalItems`, `TotalPages()`). A performer that returns `queries.Page[T]{Items, TotalItems}` is already windowed and is never paged twice.
- `RequireData` requires success and present data. A present nil is different from no data. Also available: `IsReady()`, `IsAuthorized()`, `IsValid()`, `Details().ValidationResults`.
- Seed query state through the performer's injected dependency, the same way as for commands.

## Observable query scenario

```go
watch := arctest.NewObservableQuery[Parcel](app, "Parcel.Watch")
results, err := watch.Capture(t.Context(), queries.Request{}, arctest.CaptureOptions{MaxResults: 2})
```

- Use this for queries registered with `queries.RegisterObservable` (sources such as `observable.FromProducer`, `NewSubject`, `NewState`). It runs admission, rendering, interception and emission guards.
- `Capture` returns when the source completes or fails, on timeout or cancellation, or once `MaxResults` results arrive (that counts as success). Zero options mean 16 results, 1 MiB and a five-second timeout.
- Earlier results come back alongside any error. Exceeding `MaxBytes` returns `arctest.ErrCaptureCapacity`.
- A plain `NewQuery` against an observable query takes a single snapshot.

## Event scenario

```go
scenario := chronicletest.NewEventScenario(t, chronicletest.Config{Registry: registry})
if err := scenario.Given(t.Context(), "parcel-1", ParcelRegistered{Recipient: "Dock 4"}); err != nil {
    t.Fatal(err)
}
result, err := scenario.EventLog().Append(t.Context(), "parcel-1", ParcelDispatched{Depot: "north"})
if err != nil || result.Disposition != eventsequences.Committed {
    t.Fatalf("append = %+v, %v", result, err)
}
history, _ := scenario.EventLog().ReadSource(t.Context(), "parcel-1", eventsequences.SourceFilter{})
```

- `Config`: `Registry` (required), `Engine` (`chronicletest.Substitute` is the zero value; `Kernel` uses a real server), `ConnectionString` (required for `Kernel`), `Store` (defaults to a unique `scenario-…` store), `Namespace` (defaults to Default), `Naming` (`chronicletest.CSharpScenarioNaming` for camelCase), `Services`, and `Development` (accepts the development certificate).
- `New…Scenario(t, cfg)` registers cleanup automatically. `Open…Scenario(ctx, cfg)` returns an error, and you call `Close()` yourself; for an event or projection scenario with `Engine: Kernel` and no connection string that error is `chronicletest.ErrKernelUnavailable`. `OpenReactorScenarioForID(ctx, cfg, id)` is the by-ID form.
- A scenario is a serial fixture: create one per test and never call its methods from several goroutines.
- `Given(ctx, source, values...)` appends in order through the production path. Events already appended stay if a later one fails.
- `EventLog()` is the production sequence. Act and assert with `Append`, `AppendMany`, `ReadSource`, `ReadFrom`, `Tail`, `HasEvents`.
- Domain rejections come back in the result with `err == nil`: `Disposition` is `Rejected`, and `ConstraintViolations` (`ConstraintName`, `Message`) or `ConcurrencyViolations` (`Expected`, `Actual`) are set. `result.Err()` promotes them to an error. `Unknown` disposition never means success.
- Concurrency: `eventsequences.WithScope(eventsequences.Scope{Expectation: eventsequences.Exact(n)})` or `NoMatchingEvent()`.
- The substitute accepts an **events-only registry**. A registry that also declares constraints, read models, projections, reducers or reactors fails construction with `ErrFidelityUnavailable`: give the scenario a registry holding just the event types, or use `Engine: Kernel` for the full one. Constraint and concurrency behaviour always needs `Engine: Kernel`.
- `scenario.Client` and `scenario.Store` are the production client and the isolated event store, for reads the helpers do not wrap. Do not replace them.

## In-memory event store

When the code under test takes a `*chronicle.EventStore`, give it a private one without a kernel:

```go
memory := chronicletest.NewInMemoryEventStore(t, chronicletest.Config{Registry: registry})
log := memory.Store.EventLog()
```

- It accepts a full registry but registers only the event types: projections, reducers and reactors do not run as observers.
- Single and same-source batch appends and finite event reads work. `Get` on a passive reducer read model and `GetAll` with an event count fold the stored events. Projection reads return `chronicle.ErrUnsupported`.
- Appends of an event type that a constraint names, or that has several generations, return `chronicle.ErrUnsupported` and store nothing. So do appends that request a concurrency check. Protected event registrations are refused.
- `OpenInMemoryEventStore(ctx, cfg)` returns an error instead of failing the test, and you call `Close`. Pass neither a kernel engine nor a connection string.

## Read-model scenario

```go
scenario := chronicletest.NewReadModelScenario[Parcel](t, chronicletest.Config{Registry: registry})
_ = scenario.Given(t.Context(), "parcel-1", ParcelRegistered{Recipient: "Dock 4"}, ParcelDispatched{Depot: "north"})
instance, err := scenario.Instance(t.Context())
if err != nil || !instance.Exists || instance.Value.Depot != "north" {
    t.Fatalf("instance = %+v, %v", instance, err)
}
```

- The scenario uses the producer registered for `M`. Pass `chronicletest.ReadModelOptions[M]{Projection: &declaration}` to replace it.
- **Reducers** fold in-process and require `Substitute`; with `Kernel` they fail with `ErrFidelityUnavailable`. `Initial: &state` seeds each source's starting state.
- **Projections** replay on the real kernel only (`Engine: Kernel`). Initial state is unsupported, and a registry that also contains reactors or reducers is refused. `StrictEventSubscription: true` makes `Given` return `chronicletest.ErrUnsubscribedEventSeeded` before appending an event the projection does not subscribe to.
- Reads: `Instance(ctx)` returns the single instance and fails with `ErrAmbiguousInstance` if there are several. `InstanceFor(ctx, key)` reads by projected key. `Instances(ctx)` returns `map[readmodels.Key]M`. `readmodels.Instance` carries `Value`, `Exists` and `LastHandled`.
- `SeedReadModel(key, value)` seeds a dependency model read through `ReadModels()`, not the model under test.

## Reactor scenario

```go
scenario := chronicletest.NewReactorScenario[*DispatchNotifier](t, chronicletest.Config{Registry: registry})
_ = scenario.SeedReadModel("parcel-1", Parcel{Recipient: "Dock 4"})
if err := scenario.Given(t.Context(), "parcel-1", ParcelDispatched{Depot: "north"}); err != nil {
    t.Fatal(err)
}
chronicletest.ShouldHaveProduced(t, scenario.Produced(), func(n NotifyRecipient) bool { return n.Depot == "north" })
```

- `NewReactorScenario[R]` activates the registered reactor `R` through its real production plan. `NewReactorScenarioForID(t, cfg, id)` selects a callback-registered reactor by ID.
- Each `Given` call is one batch: batch methods get all the values in one call, then per-event handlers run. Handler errors and panics surface immediately. A deferred partition returns `*observation.DeferredError`.
- `Produced()` lists recorded handler results (returned events and commands). The scenario records them; it does not execute or persist them. Use `ShouldHaveProduced[T](t, produced, pred)` (a nil predicate matches any `T`, and the match is returned) and `ShouldNotHaveProduced[T](t, produced)`.
- Writes inside handlers are refused. Effects go through the return value. Kernel observer retries, checkpoints and quarantine are not simulated.

## Fidelity and the running kernel

- `scenario.Fidelity().Substitutions()` lists the layers the scenario fakes. Layers are `Constraints`, `Concurrency`, `Encryption`, `ProjectionExecution`, `ObserverLifecycle`, `DurableStorage`, `DeliveryMetadata`, `ReadModelStorage`, `EffectAcceptance`, `MultiNode`, `SchemaValidation`, `EventHashing` and `Authorization`.
- Before an assertion that depends on a layer, call `chronicletest.RequireFidelity(t, scenario.Fidelity(), chronicletest.Constraints)`. Name the layers: with no arguments it requires every layer, which always fails. Passing proves the layer is real, not that the behaviour happened, so assert the outcome too. Outside a test helper, `scenario.Fidelity().Require(layers...)` returns the same refusal as an error wrapping `ErrFidelityUnavailable`.
- Substitute and reactor scenarios fake every layer. The kernel engine fakes only `Encryption`, `MultiNode` and `SchemaValidation`; projection scenarios add the observer, storage, delivery and effect layers.
- Kernel fixtures: set `Engine: chronicletest.Kernel` and pass `ConnectionString` explicitly, for example from `os.Getenv("CHRONICLE_INTEGRATION_CONNECTION_STRING")` (the kit does not read it). An empty connection string makes `New…Scenario` skip the test. A configured but unreachable server fails it.
- Every scenario gets a unique store unless you set `Store`, and `Close` never deletes remote data. Use an isolated store per test.

## Not supported in this SDK

- **Asserting appended events through an Arc command scenario.** No Arc+Chronicle test kit exists, and the returned `EventBatch` is opaque. Test the pure decision function for the events a command produces, test the wiring once with an `arctest` scenario, and test append rules (constraints, concurrency) with a kernel `EventScenario`.
- **Allowed validation severity or per-call execute options in `arctest`.** `Execute` takes no options. Call `commands.Execute[R](ctx, app.Commands(), value, commands.ExecuteOptions{AllowedSeverity: &s})` on an app you build and start yourself.
- **Simulated refusals, competing appends, event routes and decision-read seeding as test helpers.** Inject a fake through the handler closure, or use a kernel `EventScenario` with `Exact`/`NoMatchingEvent` expectations.
- **Occurrence, graph and HTTP-host scenarios.** Not available. Use HTTP contract tests against a running host, and a kernel `EventScenario` with `EventLog()` reads for log assertions.
- **Projection evaluation without a kernel.** Projections never run in-process. Use `Engine: Kernel`, or move the logic into a reducer.

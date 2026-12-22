# Deliver a slice in Go

## Contents

- Layout
- Host wiring
- State Change
- State View
- Reactions
- Proving the slice
- Client and running catalog
- Gates
- Not supported in this SDK

Names (`Permits/Issuing/Issue`, `IssuePermit`, `PermitIssued`) are illustrative; use the application's own.
Packages: `github.com/cratis/arc.go` (`arc`, `commands`, `queries`, `validation`, `identity`, `arctest`),
the separate nested module `github.com/cratis/arc.go/integrations/chronicle` (imported here as
`integration`) with its `sdk` package, and `github.com/cratis/chronicle.go` (`chronicle`, `projections`,
`readmodels`, `reactors`, `events`, `chronicletest`).

## Layout

A slice is one Go package; the directory mirrors `<Module>/<Feature>/<Slice>` in lowercase. Shared
concepts live in the feature package, and one composition package (usually `main` or `internal/app`)
calls each slice's registration function.

```text
permits/issuing/
  concepts.go          shared identifiers of the feature
  issue/issue.go       IssuePermit, PermitIssued, Register(builder)
  issue/issue_test.go  the slice's specifications
  active/active.go     ActivePermit read model, projection, queries
```

Public identity never comes from the import path or folder. Give the package a logical namespace with
the package-doc directive `//arc:namespace Permits.Issuing.Issue` when you generate adapters, or with
`arc.Options{Namespace: ...}` / `commands.WithNamespace[C](...)` when you register by hand. The generated
TypeScript folder follows that namespace.

## Host wiring

Register Chronicle artifacts first, then build the client, the integration and the Arc builder, in this
order. Check every error.

```go
registry := chronicle.NewRegistry()
issued, err := chronicle.RegisterEvent[PermitIssued](registry)
active, err := chronicle.RegisterReadModel[ActivePermit](registry)
err = registry.AddProjection(projections.ModelBound(active, projections.FromEvent(issued)))
client, err := chronicle.NewClient(chronicle.WithRegistry(registry),
    chronicle.WithAppendOriginResolver(sdk.ResolveAppendOrigin), chronicle.WithConnectionString(endpoint))
builder, err := arc.NewBuilder(arc.Options{Namespace: "Permits"})
adapter, err := sdk.New(client, sdk.Config{Store: "parking", OwnClient: true,
    StartupNamespaces: []chronicle.Namespace{chronicle.DefaultNamespace}})
err = sdk.BindReadModel(adapter, active) // only for models a command reads
err = adapter.Install(builder)           // after ConfigureCommand, before Build
err = issue.Register(builder)
app, err := builder.Build()
// run: app.Start(ctx); bind reactor bridges; adapter.Start(ctx); app.Run(ctx, addr)
// stop: app.Shutdown(ctx), then adapter.Close()
```

Gotchas:

- Construction, `Install` and `Build` do no network I/O. Start Arc, then `adapter.Start(ctx)`, and serve
  HTTP only after it succeeds.
- Without `chronicle.WithAppendOriginResolver(sdk.ResolveAppendOrigin)` on the client, appends made
  inside a handler are not attributed to the command; it cannot be added later.
- Tenancy selects the namespace: the default tenant maps to `Default`; set `sdk.Config.Namespace` to map
  other tenants.
- `chronicle.WithDevelopmentDefaults()` relaxes connection defaults for local work only.

## State Change

```go
type IssuePermit struct {
    PermitID string `json:"permitId" arc:"key"`
    Plate    string `json:"plate" validate:"required"`
}

type PermitIssued struct {
    Plate string `json:"plate"`
}

func (c IssuePermit) Handle(context.Context) (commands.Outcome[commands.NoResponse], error) {
    return commands.Effects[commands.NoResponse](decideIssue(c)), nil
}

// decideIssue is pure so a specification can assert the event without a store.
func decideIssue(c IssuePermit) PermitIssued { return PermitIssued{Plate: c.Plate} }

func Register(builder *arc.Builder) error {
    return commands.Register[IssuePermit](builder, commands.Handle(IssuePermit.Handle))
}
```

- **Event source key.** The returned events are appended to the source that the integration resolves.
  It checks, in order: a `GetEventSourceID() integration.EventSourceID` method; a `Source` callback set
  with `integration.ConfigureCommand[C](adapter, integration.CommandOptions{...})`; a field of type
  `integration.EventSourceID` or tagged `arc:"key"`. A command with none of these gets a **new random
  source on every execution**. A declared but empty key is Unspecified.
- **Returned events.** Return them; do not append in the handler. `commands.Effects[commands.NoResponse]`
  is the void form. Without the integration installed, a successful execution fails because nothing
  consumes the returned event.
- **Response value.** Return `(commands.Outcome[integration.EventSourceID], error)` with
  `commands.Respond(id, PermitIssued{...})`; `id, err := integration.NewEventSourceID()` creates one. A
  response of that type also becomes the target of the bare events.
- **Another entity.** `integration.EventForSource(id, event, options...)` inside
  `integration.Events(...)` names the target explicitly; it wins over the response. Use `EventsWithScopes`
  for concurrency scopes (`cratis-arc-declare-command`).
- **Event type.** `chronicle.RegisterEvent[E](registry)` gives the stable identifier; register every type
  you return (`cratis-chronicle-record-event` (where installed), `cratis-chronicle-evolve-event` where installed).
- **Validation.** `validate:"required"` rejects nil and blank strings, not zero numbers or false; portable
  `rules` tags and `commands.WithValidator[C]` cover the rest (`cratis-arc-validate-command`). A rule
  checked in the handler returns `validation.Reject(validation.Result{Severity: validation.Error,
  Message: "...", Members: []string{"plate"}})`.
- **Rule over stored state.** `sdk.EnableDecisions(builder, adapter)` and `sdk.ReadDecision` inside the
  command (`cratis-chronicle-protect-decision`).
- **Uniqueness, authorization, operations.** `cratis-chronicle-constrain-append`,
  `cratis-arc-authorize-request` (where installed) (`commands.WithAuthorization`, or `authorize:"roles=Clerk"` on a blank
  `_ struct{}` field), `cratis-arc-declare-operation` (where installed).
- **Secret field.** Command field values reach the causation of appended events only through the
  integration's explicit `Audit` function; without one, none are recorded. There is no not-audited
  marker: never return a secret or personal data from `Audit`.

## State View

- **Read model and projection.** `chronicle.RegisterReadModel[M]` plus `registry.AddProjection(
  projections.ModelBound(model, ...))`; mark the identity field `chronicle:"key"`. Mapping tags are in
  `cratis-chronicle-project-view`. `projections.Passive()` computes the model on read instead of observing;
  do not use it for a view that must stay current. Reducers: `chronicle.RegisterReducer[R, M]`
  (`cratis-chronicle-reduce-state` where installed).
- **Snapshot query.** Register with `queries.Register[M](builder, "ByPermit", queries.Function(...))` and
  read inside it with `readmodels.For(store.ReadModels(), model).Get(ctx, readmodels.Key(id))`, where
  `store, err := client.EventStore(ctx, "parking", chronicle.WithNamespace(ns))` uses the request tenant's
  namespace. Check `instance.Exists` before `instance.Value`.
- **Observable query.** `queries.RegisterObservable[M]` returning an `observable.Source`. Arc does not
  watch a Chronicle read model by itself: feed the source from the storage the projection writes or
  from the actual change source, as Live hosting in the `cratis-arc-expose-query` Go reference shows.
- **Paging and sorting.** `cratis-arc-page-query` (where installed).

## Reactions

A reactor hands follow-up commands to the Arc pipeline through a bridge. Wire it before the client is
built and bind it after the app is built:

```go
system := identity.System("PermitAutomation")
bridge, err := integration.NewReactorCommands(integration.ReactorCommandOptions{
    Store: "parking", Principal: &system, Replay: integration.LiveOnly})
effects, err := sdk.CommandEffects(bridge, reflect.TypeFor[NotifyHolder]())
err = chronicle.RegisterReactorSideEffectHandler(registry, effects) // before NewClient
// ... build app ...
err = bridge.Bind(app) // after app.Start, before adapter.Start

type PermitNotices struct{}

func (PermitNotices) Issued(_ context.Context, e PermitIssued, meta events.Context) (NotifyHolder, error) {
    return NotifyHolder{PermitID: string(meta.SourceID), Plate: e.Plate}, nil
}
// chronicle.RegisterReactor[PermitNotices](registry, func() PermitNotices { return PermitNotices{} },
//     reactors.WithID("permit-notices"))
```

- The returned command is preflighted and executed through authorization and validation before the event
  is acknowledged. A slice of commands runs in order and stops at the first failure.
- Imperative form inside a handler: `bridge.Execute(ctx, sdk.DeliveryFrom(meta, delivery), cmd)` with a
  `reactors.Delivery` parameter.
- **System roles.** `Principal` is required. `identity.System(roles...)` is an authenticated actor whose
  roles must satisfy the command's authorization; it does not bypass it. Event `CausedBy` never grants
  roles.
- **Once-only.** `integration.LiveOnly` skips replayed deliveries (recommended); `IncludeReplay` runs
  them. `reactors.OnceOnly(...)` on the reactor excludes methods from replay. Neither prevents
  redelivery after a failure: earlier commands stay committed, so make the follow-up idempotent with the
  delivery ID.
- Reactor options, inputs and inbox subscriptions: `cratis-chronicle-react-to-fact`.

## Proving the slice

Go specifications are `go test` functions (`cratis-specifications-exercise-backend`).

```go
func TestIssuingRecordsThePlate(t *testing.T) {
    if e := decideIssue(IssuePermit{PermitID: "p-1", Plate: "AB 123"}); e.Plate != "AB 123" {
        t.Fatalf("plate = %q", e.Plate)
    }
}

func TestIssuingWithoutAPlateIsRefused(t *testing.T) {
    builder, err := arc.NewBuilder(arc.Options{Namespace: "Permits"})
    if err != nil { t.Fatal(err) }
    if err := Register(builder); err != nil { t.Fatal(err) }
    command := arctest.NewCommand[IssuePermit, commands.NoResponse](arctest.New(t, builder))
    result, err := command.Execute(t.Context(), IssuePermit{PermitID: "p-1"})
    if err != nil { t.Fatal(err) }
    arctest.RequireValidationErrors(t, result.Details().ValidationResults)
}
```

- A validation refusal never reaches `Handle`, so nothing is returned for appending; assert the member
  (`plate`), not the message.
- The returned event batch is opaque to `arctest`: prove the exact event with the pure decision
  function, and prove "appended once" on a real store (step 5 of the default path, or a
  `chronicletest` kernel scenario).
- Read models: `chronicletest.NewReadModelScenario[M]`; projections need `Engine: chronicletest.Kernel`.
  Reactors: `chronicletest.NewReactorScenario[R]` with the same registry, including the
  `CommandEffects` handler; `Produced()` records returned commands without executing them.

## Client and running catalog

- Generate adapters and the TypeScript client with `arc-gen` from the module root:
  `GOWORK=off GOTOOLCHAIN=local arc-gen -config arc-gen.json ./permits/...`. It writes
  `zz_arc_generated.go` per package with `RegisterArtifacts(builder)`; call that instead of hand
  registration. Mark the command `//arc:command`; a handler that returns only `error` needs nothing
  more, but one returning a value other than `Outcome[R]` needs `response=none` or a value contract. Details: `cratis-arc-generate-proxies` (where installed).
- `/.cratis/commands` and `/.cratis/queries` are anonymous by default in `Development` and require
  authentication by default elsewhere. Override with `Introspection.RequireAuthentication`, or set
  `Introspection.Roles` to require authentication and any listed role. Without configured authentication,
  the default protected endpoints are unmapped; explicitly requiring authentication or roles fails
  startup. `Introspection.Enabled` set to false removes the catalogs.

## Gates

| Phase | Command | Passes when |
| --- | --- | --- |
| Backend | `go build ./...` and `go vet ./...` in the owning module | No errors |
| Specifications | `go test ./permits/issuing/...` | The slice's tests ran and passed; `[no test files]` or "no tests to run" is not a pass |
| Generation, if used | `arc-gen -config arc-gen.json -check ./permits/...` | No missing, changed or obsolete adapters or proxies |
| Frontend, if present | the frontend's lint and build | No errors |

Generate and test with the same build tags, `GOOS` and `GOARCH` as the host.

## Not supported in this SDK

- Asserting appended events through an Arc command scenario: no Arc and Chronicle test kit exists; use
  the pure decision function plus a check against a real store.
- Runtime discovery of commands, queries or reactors: register each explicitly or through `arc-gen`.
- Automatic live updates from a Chronicle read model on an Arc query: feed the observable source as the
  `cratis-arc-expose-query` Go reference shows.
- `cratis screenplay conform` (code against model) and publishing as an MCP tool are .NET-only: use
  `cratis screenplay conform-namespace` against the running store and expose the operation from a C#
  service.

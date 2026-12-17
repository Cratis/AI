# Go: declare a model-bound Arc command

## Contents

- The default: a struct with `Handle`
- Registration options
- Dependencies
- Prepare values
- What `Handle` may return
- Command key and current state
- Command context
- Consume a returned value on the server
- Return Chronicle events
- Traditional actions
- Not supported in this SDK

Prerequisite: the `github.com/cratis/arc.go` module. Commands are registered explicitly before the builder is built; there is no source scan and no reflective invocation. The parcel names are illustrative: the application's own domain language replaces them.

## The default: a struct with `Handle`

Create the host with `arc.NewBuilder(arc.Options{})`, register the slice, then call `builder.Build()`; check each error. The command is a named struct; its receiver is the decoded request. Export caller inputs, name them with `json`, validate required values explicitly, and use pointers for nullable fields (e.g. `Note *string`); do not use a zero scalar to distinguish omission from an explicit zero.

```go
package parcels

import (
    "context"

    arc "github.com/cratis/arc.go"
    "github.com/cratis/arc.go/commands"
)

type RegisterParcel struct {
    ParcelID string `json:"parcelId" arc:"key" validate:"required"`
    Recipient string `json:"recipient" validate:"required"`
}

// recordParcel is the slice’s persistence function.
func (c RegisterParcel) Handle(ctx context.Context) (string, error) {
    if err := recordParcel(ctx, c.ParcelID, c.Recipient); err != nil {
        return "", err
    }
    return c.ParcelID, nil
}

func Register(builder *arc.Builder) error {
    return commands.Register[RegisterParcel](builder, commands.Handle(RegisterParcel.Handle))
}
```

- A method that returns a value is registered with the method expression: `commands.Handle(C.Handle)`.
- A command implementing exactly `Handle(context.Context) error` needs no adapter: `commands.Register[C](builder)`.
- `commands.Void(call)` adapts any other error-only `func(C, context.Context) error`.
- Pointer and value receivers are distinct registrations; a value registration never synthesizes a pointer receiver.
- Check the returned error. Finish every registration before `Build`; building seals the registry.
- Calling `Handle` directly bypasses authorization, validation and returned-effect handling. Execute through the pipeline.

## Registration options

Pass options after the handler. A repeated singular option or a second handler fails registration.

| Option | Effect |
| --- | --- |
| `WithName[C](name)`, `WithNamespace[C](ns)` | Public identity. Defaults to the type name and the registry's configured namespace; never derived from the import path. |
| `WithPath[C](path)` | Explicit route. |
| `WithDescriptor[C](metadata.Command{...})` | Pins the whole descriptor; individual options override it. |
| `WithExcludeFromDiscovery[C](true)` | Hides discovery, not the execution or validation routes. |
| `WithKey[C](func(C) (string, bool))` | Selects the command key. |
| `WithAuthorization[C](metadata.Authorization{...})` | Declares access (`cratis-arc-authorize-request` skill where installed). |
| `WithValidator[C]`, `WithScopedValidator[C]`, `WithoutModelValidation[C]`, `WithBlockOnValidationSeverity[C]` | Validation (`cratis-arc-validate-command`). |
| `WithResponseType[C, R]()`, `WithNoResponse[C]()` | Enforces the client response contract. |
| `WithOperations[C]()` | Declares that an `Outcome` may carry operations (`cratis-arc-declare-operation` skill where installed). |
| `WithPreparationDependencies[C](keys...)`, `WithHandlingDependencies[C](keys...)` | Declares the dependency keys each stage resolves so `Build` can check them. |

For example, pass `commands.WithPath[RegisterParcel]("/parcels/register")` to stabilize the route, or `commands.WithBlockOnValidationSeverity[RegisterParcel](validation.Warning)` to block warnings as well as errors. `WithAuthorization` replaces rather than adds to the descriptor’s access declaration.

Metadata may also sit on a blank field: `` _ struct{} `json:"-" arc:"command,name=ShipParcel,path=/parcels/ship" authorize:"roles=Dispatcher|Admin"` ``.

## Dependencies

There is no ambient service provider. Choose by need:

- A closure passed to `commands.Handle` captures application-owned services.
- `commands.Invoke(func(ctx, *commands.Invocation, C) (O, error))` receives the invocation for stage-local facilities.
- `commands.Scoped(func(ctx, S) (commands.Handler[C, O], error))` builds the handler from the execution's scoped resources.

## Prepare values

```go
// loadParcel reads state; markShipped performs the change.
func (c ShipParcel) Provide(ctx context.Context) (Parcel, error) { return loadParcel(ctx, c.ParcelID) }

func (c ShipParcel) Handle(ctx context.Context, parcel Parcel) (string, error) { return markShipped(ctx, parcel) }

err := commands.Register[ShipParcel](builder, commands.WithProvide(ShipParcel.Provide, ShipParcel.Handle))
```

`WithProvide` passes one typed payload to `Handle` after authorization and input validation; put several prepared values in one struct. Use `WithPreparation` when `Provide` must return a control: `commands.Provided(value)` continues, `commands.ProvidedWith(value, control)` adds a verdict, and `commands.StopProviding[P](control)` always skips `Handle`. Always return one of these three: a zero `commands.Preparation` fails the command with `commands.ErrInvalidPreparation`. `commands.Prepare` is the `Invocation`-receiving form. Validate-only execution invokes neither stage.

## What `Handle` may return

| Return | Meaning |
| --- | --- |
| A non-nil value | The client response, unless a consumer handles it. |
| `commands.NoResponse` or nil | Success without a response. |
| One `validation.Result` | Validation control; it stays in the result. |
| `authorization.Decision` | Authorization control. |
| `commands.Respond[R](response, effects...)` | One reserved response; every effect must be consumed on the server. |
| `commands.Effects[R](effects...)` | Server-consumed values only. |
| `commands.Values[R](values...)` | At most one unhandled value becomes the response; ambiguity fails before any effect runs. |
| `commands.Control[R](fragment)` | Merges an infrastructure verdict explicitly. |

Declare the return type as `commands.Outcome[R]` for the last four. Slices, arrays and maps are single values and are never flattened. A bare `[]validation.Result` or a bare `commands.Result` is an ordinary payload, not a control. An effect no consumer accepts fails the command. To refuse a decision in a typed value-returning handler, return the zero response and `validation.Reject(validation.Result{Severity: validation.Error, Message: "Parcel already dispatched"})`. For an operation registered with `commands.RegisterOperation`, e.g. `PrintLabel`, return `commands.Respond(c.ParcelID, PrintLabel{ID: c.ParcelID})` with `WithOperations` on the command; do not also execute it yourself.

## Command key and current state

Key precedence: a registered `KeyResolver` (`Registry.AddKeyResolver`), then `GetKey() string` on the command (`commands.KeyProvider`), then `WithKey` or the single field tagged `arc:"key"`. A field named `ID` is not a key by convention; several key tags fail configuration.

A read model becomes a command dependency through `commands.RegisterReadModelProvider[M]` on `builder.Commands()`. Inside `Invoke` or `Prepare`, `commands.RequireReadModel[M](ctx, inv)` refuses the command when the model is absent, `commands.ReadModelOrNil[M]` returns nil, and `commands.ResolveReadModel[M]` reports existence. A missing key is a malformed request. For a different lookup key, load explicitly in preparation; do not assume ordinary reads enforce freshness.

For a Chronicle decision whose correctness depends on current state, install the SDK integration, then call `decisions, err := sdk.EnableDecisions(builder, adapter)` (`sdk` is `github.com/cratis/arc.go/integrations/chronicle/sdk`). Pair `commands.WithProtectedDecisions[ShipParcel]()` with `commands.WithoutModelValidation[ShipParcel]()`; custom validators and command operations cannot participate. In `commands.Prepare`, read `d, err := sdk.ReadDecision(ctx, inv, decisions, parcels, readmodels.Key(c.ParcelID))`, where `parcels` is the registered Chronicle read-model handle. Propagate errors; pass `commands.Provided(d)` to the handler and branch on `d.Instance().Exists` and `.Value`. The protected read is verified before handling and enrolled for commit. For deliberately advisory snapshots select `WithUnprotectedDecisions` instead; unmarked commands cannot enroll decision reads.

## Command context

`snapshot, ok := commands.ContextFrom(ctx)` retrieves an immutable snapshot: descriptor, decoded command, correlation, receipt, principal, tenant, context values, caller allowance, validate-only flag, selected response and resolved key. Add values for every command with `Registry.AddContextValuesProvider`; providers run before authorization, so keep them cheap and free of writes. `Invocation.SetValue` changes values for later callbacks only; check `err := inv.SetValue("depot", depot)` rather than mutating the snapshot. Never use arbitrary context values as proof of identity.

At setup use `r := builder.Commands()` and check each registration: `r.AddFilter("maintenance", gateFactory)` for a general execution gate, `r.AddAuthorizationFilter("depot-access", accessFactory)` for access verdicts, `r.AddExecutionScope("timing", timingFactory)` to bracket execution with `Begin` and `Complete`. Factories take `(context.Context, *execution.Scope)` and return the corresponding extension interface plus error. A generic filter failure is not an authorization verdict.

## Consume a returned value on the server

```go
err := commands.RegisterResponseValueHandler[ParcelLabel](builder.Commands(), "labels",
    func(context.Context, *execution.Scope) (commands.ResponseValueHandler, error) {
        return labelPrinter, nil
    })
```

The handler implements `CanHandle(commands.CommandContext, any) bool` and `Handle(context.Context, *commands.Invocation, any) (commands.Result[commands.NoResponse], error)`. Return `commands.Success(id)` to continue. The typed registration declares the handled type; `AddResponseValueHandler` registers an untyped runtime matcher instead. Implement `UpdateContext(context.Context, *commands.Invocation, any) error` too if response selection needs context from the value. Prefer an operation for work one command triggers.

## Return Chronicle events

An arbitrary event-shaped struct does not append itself. With `github.com/cratis/chronicle.go`, register the concrete event using `chronicle.RegisterEvent[ParcelRegistered](registry)`. Construct the client with that registry and `chronicle.WithAppendOriginResolver(sdk.ResolveAppendOrigin)`, then `adapter, err := sdk.New(client, sdk.Config{Store: "shipping"})`. Check errors, configure per-command routing **before** `adapter.Install(builder)`, and install before build. In the following snippet `chronicle` denotes the Arc integration, not the Chronicle client package. With the Chronicle integration module installed on the builder and the event registered in its catalog, return an event batch:

```go
func (c RegisterParcel) Handle(context.Context) (chronicle.EventBatch, error) {
    return chronicle.Events(chronicle.EventForSource(
        chronicle.EventSourceID(c.ParcelID), ParcelRegistered{Recipient: c.Recipient},
    )), nil
}
```

Register it with `commands.WithNoResponse[RegisterParcel]()`. `chronicle.Events` groups event values and `chronicle.EventForSource` names each event's target explicitly. The integration is a separate nested module (`github.com/cratis/arc.go/integrations/chronicle`); without it, do not claim an append.

A registered bare fact can be returned directly with a no-response contract. For an implicit event target, `GetEventSourceID() chronicle.EventSourceID` takes precedence over the configured `Source` callback, then semantic source-ID or key fields. A selected response of semantic source-ID type overrides that target for implicit entries; an explicit `EventForSource` wins. For example, `commands.Respond(id, fact, chronicle.Subject(operator))` with `id` of type `chronicle.EventSourceID` both returns and targets that ID. Entry subject overrides command subject, which overrides returned subject. For a shared route, call `chronicle.ConfigureCommand[RegisterParcel](adapter, chronicle.CommandOptions{Route: chronicle.Route{SourceType: "Parcel", StreamType: "dispatch"}})` before installation. `Source` and `Subject` callbacks derive defaults from the command; `Sequence` selects the sequence. `ConcurrencySourceType`, `ConcurrencyStreamType` and `ConcurrencyStreamID` narrow the implicit concurrency filter.

```go
id := chronicle.EventSourceID(c.ParcelID)
entry := chronicle.EventForSource(id, ParcelRegistered{Recipient: c.Recipient},
    chronicle.WithRoute(chronicle.Route{StreamType: "dispatch", StreamID: depot}),
    chronicle.WithSubject(operator), chronicle.WithTags("dispatch"),
    chronicle.WithNamedTags(chronicle.NamedTag{Name: "depot", Value: depot}))
return chronicle.EventsWithScopes([]chronicle.EventValue{entry}, chronicle.LabeledScope{
    Label: string(id), Filter: chronicle.Filter{Source: id},
    Expectation: chronicle.Expectation{Kind: chronicle.NoMatchingEvent},
}), nil
```

To decide against the state folded from one event source's own history, read [Go: decide in a Chronicle aggregate](go-aggregate.md). For adapter configuration, reading a Chronicle read model in a command and reacting to failed or uncertain commits, read [Go: configure the Chronicle integration](go-chronicle.md). For field naming, nullable and tri-state fields, enums sent by name and polymorphic fields, read [Go: the JSON wire contract](go-wire.md).

`WithOccurred(at)` records the occurrence time; `WithCausation(causes...)` carries trusted audit context, not credentials. `EventsWithScopes` can check expectations even with no entries. To record a fact and the follow-up that ends it, return `chronicle.EventsWithSchedules(events, chronicle.Schedule(key, due, TrialExpired{}))` (`ScheduleForSource` for an explicit source): Arc commits the events and the schedules in one transaction, scheduling the same key again replaces the pending one, and event types with personal or protected data are refused. Keep related entries in one batch for the integration’s transaction owner rather than making separate append calls.

## Traditional actions

`arc.NewActionHandler` adapts a plain function over a method-free input struct to an HTTP handler with the command result envelope. Mount it yourself on the action path and on its `/validate` path. It is not a command pipeline: no `Provide`, catalog authorization, operations, response value handlers or event handling. Protect the route with your own middleware. Use it only for an endpoint that cannot be a model-bound command.

For an action returning `arc.ActionResult`, build `h, err := arc.NewActionHandler(dispatch, arc.ActionOptions[DispatchInput]{Validate: validateDispatch})`; check errors from construction and from both `builder.Handle("/dispatch", h)` and `builder.Handle("/dispatch/validate", h)`. Set `Response` for an enveloped value, `ValidationResults` for findings or `Raw` for a native `http.Handler` responsible for its own response. Validation-only never invokes the action. `FromRequest` optionally binds route/query scalars; nondefault request values fill default body fields. Only errors block by default; `TreatWarningsAsErrors` also blocks warnings unless the caller ignores warnings. `MaxBodyBytes`, `MaxQueryBytes` and `MaxResponseBytes` bound body, query and enveloped output (defaults 1 MiB, 8 KiB and 16 MiB).

## Not supported in this SDK

- Generated arguments, reflective argument resolvers and assembly scanning: compute server-only values in preparation, pass typed dependencies and register commands explicitly.
- Tuple/union reflection: use `Outcome[R]` or a single typed response.
- Offset requirement attribute: accept a string and validate an offset-bearing timestamp (for example with `time.Parse(time.RFC3339, value)`) before handling.
- Declarative availability: use a registered filter for a gate and an authorization filter for access.
- Returned stream completion: arrange explicit lifecycle work in the owning service after successful commit; never retry an append just to complete a stream.
- Field-level command audit exclusion: keep secrets out of the command and its causation metadata; pass an opaque reference instead.
- Endpoint group and protocol-only command options: use explicit routes for naming; for private work use an internal service instead of registering a reachable command.

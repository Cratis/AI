# Project a Go read model

Use `github.com/cratis/chronicle.go` (root package `chronicle`) and its `projections`, `readmodels` and `events` packages. Start with one registry, concrete event structs, and exported model fields. Tags and fluent paths use **serialized** names. The type names below are illustrative.

```go
type DepotOpened struct { Name string `json:"name"` }
type Depot struct {
    ID string `json:"id" chronicle:"key"`
    Name string `json:"name"`
    Opened time.Time `json:"opened" chronicle:"context(@opened,from=occurred)"`
}

func register(r *chronicle.Registry) (readmodels.Model[Depot], error) {
    opened, err := chronicle.RegisterEvent[DepotOpened](r)
    if err != nil { return readmodels.Model[Depot]{}, err }
    m, err := chronicle.RegisterReadModel[Depot](r)
    if err != nil { return m, err }
    d := projections.ModelBound(m, projections.BindEvent("opened", opened), projections.FromEvent(opened))
    return m, r.AddProjection(d)
}
```

Create `r := chronicle.NewRegistry()`, call `register(r)` before `chronicle.Dial(ctx, ..., chronicle.WithRegistry(r))` with the application's connection options; close the client when done. Get the owning `store` with `client.EventStore(ctx, chronicle.StoreName("dispatch"))`. Handle each error before using its result. `DepotOpened` auto-maps `name`; its event source id identifies the depot. No alias is required when a directive names an unambiguous registered event type directly.

## Configure only what differs

| Need | Declaration |
|---|---|
| Stable identity independent of Go type moves | `projections.WithIdentifier("dispatch-depots")`; otherwise the projection normally uses the qualified model type. `readmodels.WithIdentifier` names the model, not the mapping. |
| Input other than inferred sequence | `projections.WithEventSequence(seq)` or force local log with `WithEventLog()`. By default local events select event-log; a single external origin selects that store's inbox. Do not mix external origins. Use registered typed handles (event registration can take `events.WithGeneration(g)`); don't select generations by label. |
| Source-local on-demand fold | `projections.Passive()`; keep source id as key and avoid joins. |
| Evolution metadata | `projections.NotRewindable()` marks the definition; it is not a replay lock. `projections.WithLabels("dispatch")` organizes, never filters. |
| Restrict implicit writes | `projections.NoAutoMap()` on root or node; `AutoMap()` enables it. `chronicle:"no-auto"` suppresses implicit mapping on a field; `chronicle:"not-projected"` leaves a query-owned field alone. |
| Initial state | `projections.WithInitialValues(Depot{Name:"Pending"})` or `projections.WithInitialValue(projections.Path[Depot,string]("name"), "Pending")`; values are captured at declaration time. A seed cannot create projection-owned children. |
| Storage | Pass `readmodels.WithContainerName("depots")` or `readmodels.WithSink(readmodels.Sink{Type:readmodels.SQL, ConfigurationID:"dispatch"})` at model registration. Use a configured sink; coordinate existing container changes. |
| Query indexes | Mark a field `chronicle:"index"` or use `readmodels.WithIndexes("address.city", "name")` at registration. These are separate path indexes, not a unique or composite index; do not declare the same path twice. |
| Display name | `readmodels.WithDisplayName("Depots")` at model registration changes the name shown in tooling, not the model identifier or container. |
| Declaration that needs configuration or a service | `chronicle.RegisterProjectionFactory(r, "depots", model.Descriptor(), factory, define)`: `factory` is a constructor func returning a value `P` (its parameters are resolved from the client's services), and `define` is `func(context.Context, P) (projections.Declaration, error)`. The ID must equal the declaration's identifier. Runs once at client preparation; it must not call this client. Prefer `r.AddProjection` when nothing is injected. |
| Replace a model's producer in a test | `r2, err := r.WithProjection(d)` returns a copy of the registry whose model is produced by `d` instead of its previous projection or reducer; `r` is unchanged. |
| Late addition | `result, err := store.RegisterProjection(ctx,d)` adds one ordinary projection and new model using already-known events. Not a way to replace a definition, register variants/globals or add protected/derived shapes. If `result.Published`, check `result.Wait(ctx)`: nil means registered, so create a new reader. On `chronicle.ErrProjectionRegistrationOutcomeUnknown` the addition was dropped from later submissions and may be partly applied: resolve the failure and register it again explicitly. While the outcome is still pending, do not submit again; retry with `store.WaitForRegistration(ctx)`, whose success alone does not prove this projection registered. Publication invalidates existing decision guards. |

For joins, counters, keys, children and variants see [Document mappings](go-mappings.md). For graph declarations and views see [Graphs](go-graphs.md). For querying, watching, completion and recovery see [Read and operate](go-reads.md).

## Not supported in this SDK

- No pinned generation delivery for projections (they use compatibility delivery). No projection event-output or per-stream model declaration: use an owning service with event-target/per-stream support, or a source-local passive model when the source alone identifies all relevant events.
- No composite/directional index builder: request managed sink indexes for compound query plans; `WithIndexes` does not express direction.
- No direct scalar-child/whole-event append or fluent multiplication expression: map identified child fields explicitly, supply a computed amount in the event, or use a reducer for a custom fold. For ad-hoc multiplication use PDL in a query.
- No graph read API: the client declares, validates and registers graph projections, and the kernel stores the graph. Graph views are declared but not executed. Read the graph with the graph database's own tooling.
- No graph collection expansion builder: declare separate element events. Ordinary keyed Go reads expose optional last-handled position, not a projected-event count; use snapshots for contributing history.

## Store the read model in an external service

Declare the read model with `chronicle.RegisterReadModel[T](registry, readmodels.WithExternalServiceSink("CustomersApi", "PutCustomer", "GetCustomer", readmodels.WithRemoveOperation("DeleteCustomer")))` (service, upsert, read); it serves a projection and a reducer. Replay is derived by default (`ReplayDerived`): allowed when every write operation the sink uses is idempotent, otherwise the observer is non-replayable. `readmodels.DisallowReplay()` always makes it non-replayable; `readmodels.AllowReplay()` is refused at registration, naming the operation, over a write that is not idempotent. Three terms: an *idempotent operation* is the author's statement on a write operation that repeating it leaves the same result (HTTP implies it from the verb, PUT and DELETE yes, POST and PATCH no; a gRPC write must state it); the *idempotency key* is the stable header or metadata every write carries; the *replay policy* is the sink's `replay`, which only narrows what the operations allow. Register the service first: `store.ExternalServices().Register(ctx, name, externalservices.HTTP(url), externalservices.AllowWrites(), externalservices.HTTPPutUpsert("PutCustomer", "/customers/{key}"), externalservices.HTTPDeleteRemove(...), externalservices.HTTPGetRead(...))` (one per verb; add `externalservices.Idempotent()` or `externalservices.NotIdempotent()` to override the verb); gRPC uses `GRPCUpsertWithIdempotency(name, "pkg.Service/Method", keyField, externalservices.OperationIdempotent, externalservices.WithBodyField(f))`, `GRPCRemoveWithIdempotency` and `GRPCRead` (the plain `GRPCUpsert` and `GRPCRemove` are deprecated and count as not idempotent); `WithoutBody()` sends no body. A passive model, one with personal data or one that sets another sink configuration fails with `chronicle.ErrInvalidConfiguration`. `GetAll`, `Watch` and windows return `chronicle.ErrUnsupported`; `Get` by key works. `remove` is optional (without it a removal fails the partition); `read` is required. Register the service with `allowWrites` and its operations first. The kernel refuses an unknown service or operation, a service that does not allow writes, an operation of another role and a read model with personal data. Not available: listing or observing instances (the kernel holds none), bulk writes and ETag concurrency.

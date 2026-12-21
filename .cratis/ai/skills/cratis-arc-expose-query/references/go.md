# Expose an Arc query in Go

## Contents

- Declare a read model and its queries
- Registration options
- Arguments
- Performers and dependencies
- Return shapes
- Observable sources
- Filters, renderers, interceptors and guards
- Run a query in process
- Errors to react to
- Not supported in this SDK

`ParkingPermit` and the other names below are illustrative; use the application's own domain language. Read models and results follow the Arc JSON wire contract (field naming, nulls, enums, polymorphic fields) described in the Go wire reference of `cratis-arc-declare-command`.

## Declare a read model and its queries

Use `github.com/cratis/arc.go` in the service module; `arc` denotes the root package and `queries`, `observable`, `metadata`, `serialization`, `execution` and `validation` its subpackages (`github.com/cratis/arc.go/validation` and so on). `di` is an import alias for `github.com/cratis/fundamentals.go/dependencyinjection`, a separate module; Arc has no `di` subpackage. Create `builder, err := arc.NewBuilder(arc.Options{})`, register before `app, err := builder.Build()`, then `app.Start(ctx)`; serve the application as an `http.Handler` and call `app.Shutdown(ctx)` with a fresh cleanup budget. Check each error.

A read model is an ordinary named struct with explicit `json` tags. Go has no static methods, so a query is a method on an unnamed value receiver, or a top-level function, that is registered explicitly. A `//arc:readmodel` comment is input for the `arc-gen` tool; by itself it registers nothing and maps no route.

```go
//arc:readmodel
type ParkingPermit struct {
    ID   string `json:"id" bson:"_id" arc:"identity"`
    Zone string `json:"zone"`
}

func (ParkingPermit) All(ctx context.Context, _ queries.NoArguments) ([]ParkingPermit, error) {
    return loadPermits(ctx)
}

err = queries.Register[ParkingPermit](builder, "All",
    queries.Function(ParkingPermit{}.All),
    queries.WithAuthorization[queries.NoArguments](metadata.Authorization{}),
)
```

`loadPermits` stands for the application's bounded read restricted to the verified principal and tenant. Configure the host authentication handler for this protected query. `Register[M, A, O]` takes the owning model `M`; the argument type and output are inferred. Handle every registration error before building. The query's full name is the model identity plus the query name (`ParkingPermit.All`), independent of the route. Registering the same identity twice fails with `ErrDuplicate`.

Call `queries.RegisterReadModel[ParkingPermit](builder, ...)` only to set shared identity, path or authorization for all of a model's queries.

## Registration options

Query options (`queries.Register` and `queries.RegisterObservable`):

| Option | Effect |
| --- | --- |
| `WithPath[A](path)` | The route |
| `WithHTTPMethod[A](method)` | `metadata.QueryHTTPGet` or `metadata.QueryHTTPQuery` restricts the endpoint to that verb |
| `WithAuthorization[A](metadata.Authorization{...})` | An empty declaration requires authentication; `Requirements` can require roles or policies; `AllowAnonymous: true` must be explicit |
| `WithArguments[A](BindArgument(...))` | Explicit argument bindings that replace compiled fields of the same name |
| `WithDependencies[A](di.KeyFor[T]())` | Declares required services so the build checks them |
| `WithValidator[A](v)`, `WithScopedValidator[A](factory, keys...)` | Validation of the bound arguments |
| `WithoutModelValidation[A]()` | Skips the argument model's declared validation |
| `WithRenderer[A, Q, R](factory, keys...)` | A renderer for this query only |
| `WithCollectionIdentity[A, T](extract)` | Overrides the server's item identity only; the JSON still needs a conventional `id` for the JavaScript client to apply replacements |
| `WithEnumerable[A]()` | Observable only: reject ordinary snapshots even with a current value |
| `WithExcludeFromDiscovery[A](true)` | Omits from discovery; not an access control |
| `WithDescriptor[A](metadata.Query{...})` | A complete explicit descriptor, for migrations |

Use `routes := metadata.DefaultOptions()` as the starting point for `arc.Options{Routes: &routes}`. Defaults: `RoutePrefix` is `api`, `SegmentsToSkip` zero, `IncludeQueryName` and `EnableQueryHTTPMethod` true. Conventional routes use the logical namespace (not the Go import path) and kebab-cased name. The default method maps GET plus QUERY when enabled. Explicit paths must be absolute literals. Keep generator settings aligned. `builder.RegisterQuery(registration)` forwards an existing opaque registration; construct one through the typed helpers rather than fabricating it.

Model options (`queries.RegisterReadModel`): `WithModelIdentity`, `WithModelName`, `WithModelNamespace`, `WithModelPath`, `WithModelAuthorization`, `WithModelExcludeFromDiscovery`. Pin the identity before renaming a model that clients consume. For declarative metadata, a single blank field can carry tags, e.g. `` _ struct{} `json:"-" arc:"readmodel,namespace=Parking,authorize"` ``; `name`, `path` and `exclude-from-discovery` also apply. Never combine anonymous access with requirements.

## Arguments

Declare a named argument struct, separate from the read model. Use `queries.NoArguments` when there is no caller input.

```go
type InZoneArguments struct {
    Zone  string                         `json:"zone" query:"required"`
    Limit int                            `json:"limit" query:"default=10"`
    Note  serialization.Optional[string] `json:"note" query:"preservePresence"`
}
```

- `required` rejects a missing value; `default=` supplies one; the two cannot combine. A supplied zero or `false` is not missing.
- Supported: primitives and named scalars, numeric enums, standard text codecs, concepts, pointers and `serialization.Optional[T]` of those, and flat collections. There is no nested-object binding.
- Names come from `json` tags and match case-insensitively. A malformed value is rejected before the performer runs.
- `page`, `pageSize`, `sortBy` and `sortDirection` are reserved.
- For the caller's own data, tag a plain `string` field `query:"callerIdentity=id"` (the `sub` claim) or `query:"callerIdentity=userName"` (`preferred_username`, else the principal name) instead of accepting an owner argument. Arc fills it from the verified principal and drops any request value under that name, in the query string, a QUERY body or a hub subscription. The field is left out of discovery, proxies and OpenAPI. A caller that is not authenticated or lacks a non-blank claim gets 403 on HTTP, SSE, WebSocket and both hubs before arguments are read; the query does not run. Any other tag form, a nested or unexported marker, or a name the host reads fails registration or `Build`.
- Lists on GET accept repeated keys and comma-separated values; use QUERY arrays for literal commas. For a custom scalar conversion use `queries.WithArguments(queries.BindArgument("zone", func(a *InZoneArguments, v string) { a.Zone = v }, queries.ArgumentOptions[string]{Required: true}))`; `DecodeText` and `DecodeJSON` select converters by input.
- HTTP QUERY sends `arguments`, `paging` and `sorting` in a JSON body.

## Performers and dependencies

For a nonstandard transport contract only, install `arc.HTTPOptions{QueryReaders: []queries.RequestReader{reader}}` in `arc.Options.HTTP`. Implement `Method() string` (GET or QUERY), `Read(context.Context, queries.ReaderInput) (queries.Request, error)` (input `Query` and `Body`), and `ResponseCacheControl() string`. One replacement per method; defaults are `QueryStringRequestReader` and `BodyRequestReader` (`no-store` for QUERY). This does not enable a disabled verb.

| Performer | Signature it adapts | Use when |
| --- | --- | --- |
| `queries.Function` | `func(ctx, A) (O, error)` | The default; capture collaborators in the closure |
| `queries.WithParameters` | `func(ctx, A, queries.Parameters) (O, error)` | The query needs the request's paging and sorting |
| `queries.Scoped` | `func(ctx, S) (Performer[A, O], error)` | Resources must be opened per operation |
| `queries.Invoke` | `func(ctx, *queries.Invocation, A) (O, error)` | The adapter needs the invocation scope |

Performer dependencies are constructed only after authorization, filters and validation pass. `queries.ContextFrom(ctx)` returns `(QueryContext, bool)` inside a performer. Use `Principal()` and `Tenant()` there, not an argument naming the caller; narrow the storage predicate before reading/counting. Do not retain `Invocation.Scope()` after its callback.

## Return shapes

| Output | Client data |
| --- | --- |
| `M`, `*M` | One model; a successful nil is a ready empty answer |
| `[]M`, `[]*M` | The collection, unpaged unless a renderer is registered |
| `queries.Page[M]{Items, TotalItems}` | An already-windowed page |
| A provider type `Q` with a registered `Renderer[Q, R]` | What the renderer produces |
| `observable.Source[O]` through `RegisterObservable` | A live query |

A bare channel or iterator is rejected; adapt it to an observable source. For already bounded lists, `queries.NewSliceRenderer[ParkingPermit](columns...)` copies, counts, stable-sorts and windows the slice; do not apply it to a provider page.

## Observable sources

```go
state, err := observable.NewState([]ParkingPermit{}, observable.SubjectOptions[[]ParkingPermit]{})
if err != nil {
    return err
}
err = queries.RegisterObservable[ParkingPermit](builder, "Live", queries.Function(
    func(context.Context, queries.NoArguments) (observable.Source[[]ParkingPermit], error) {
        return state, nil
    }), queries.WithPath[queries.NoArguments]("/api/parking/permits/live"))
```

Never share caller-specific state across tenants. Treat values as immutable after publication or set `SubjectOptions.Clone`; `Buffer` defaults to 16 per subscriber. Honor cancellation and close resources for each opened stream. Publish with `state.Publish(ctx, permits)` and check the error. `Complete()` ends the source; `Fail(err)` ends it with an error.

| Source | Use when | Snapshot GET |
| --- | --- | --- |
| `observable.NewState(initial, options)` | A current value exists | 200 |
| `observable.NewPendingState(options)` | The first value arrives later | 202 until published |
| `observable.NewSubject(options)` | Emissions without a retained value | 202 |
| `observable.FromProducer(run)` | A cancellation-aware producer callback | 202 (no current value) |
| `observable.FromIterator(open)` | An iterator with an owned early stop | 202 (no current value) |
| `observable.FromChannelFactory(factory)` | A channel with explicit cleanup | 202 (no current value) |

The performer runs once per subscription, after admission. `waitForFirstResult=true` (text `true`, not `1`) with `waitForFirstResultTimeout=<seconds>` waits for the first value; default wait 30 seconds, capped by `MaximumWait`; 408 when it expires. Transports: `Accept: text/event-stream` or a WebSocket upgrade on the route, and the hub at `/.cratis/queries/ws` or `/.cratis/queries/sse`. `Observable.AllowedOrigins` in the host options lists additional exact origins for WebSocket.

See [MongoDB and live hosting](go-live.md) for storage-backed observations, transfer modes and load limits. For delta transfer, the server keys each item by its exported `ID` or `Id` field (declared on the item or promoted from an embedded struct), or by the key `WithCollectionIdentity` extracts; the JavaScript client matches change-set items by the JSON `id` property, so that property must hold the same value. `WithCollectionIdentity` changes only the server's key; it does not rename JSON. For a generated observable collection whose item has a conventional `ID`/`Id`, the generator requires exactly one such field (embedded and JSON-hidden ones count), declared directly on the item and serialized as `id` (tag it `json:"id"`, without `omitempty` or `omitzero`); it rejects any other layout. When it emits TypeScript proxies, that `id` must also be a non-nullable scalar (string, number, UUID or enum). Without an `id` property the client can still drop a removed item whose JSON is unchanged, but cannot match replaced items reliably. A collection without a server identity always receives full snapshots, in every transfer mode. For optional change hints emit `queries.ObservedCollection[T]` from an `observable.Source[queries.ObservedCollection[T]]`.

## Filters, renderers, interceptors and guards

All are registered on `builder.Queries()` (the `queries.Registry`) as factories of type `queries.Factory[T]` (`func(context.Context, *execution.Scope) (T, error)`).

| Mechanism | Contract | Registration |
| --- | --- | --- |
| Filter | `Filter.OnPerform(ctx, *Invocation) (Result[any], error)`; `FilterFunc` adapts a function | `registry.AddFilter(name, factory, keys...)` |
| Authorization filter | `AuthorizationFilter`; wrap a filter with `AsAuthorizationFilter` | `registry.AddAuthorizationFilter(name, factory, keys...)` |
| Renderer | `Renderer[Q, R].Execute(ctx, Q, QueryContext) (RendererResult[R], error)` | `queries.RegisterRenderer[Q, R](registry, factory, keys...)` |
| Read-model interceptor | `ReadModelInterceptor[T].Intercept(ctx, T) (T, error)` | `queries.RegisterReadModelInterceptor[T](registry, name, factory, keys...)` |
| Emission guard | `EmissionGuard.Guard(ctx, EmissionContext) (EmissionVerdict, error)`; `EmissionGuardFunc` adapts a function | `registry.AddEmissionGuard(name, factory, keys...)` |

For example, pass this query option to validate a bound search before activating the performer:

```go
queries.WithValidator(validation.ValidatorFunc[InZoneArguments](func(ctx context.Context, a InZoneArguments) ([]validation.Result, error) {
    if a.Limit < 1 {
        return []validation.Result{{Severity: validation.Error, Members: []string{"limit"}, Message: "Use a positive limit"}}, nil
    }
    return nil, nil
}))
```

For a subscription-specific recheck, register `builder.Queries().AddEmissionGuard("permit-access", factory)` where the factory returns `queries.EmissionGuardFunc(checkPermitAccess)`; the callback receives a detached `EmissionContext`, not a service resolver. Scope the check by query identity and use verified caller context. Errors fail closed.

An authorization filter cannot replace declaration and tenant admission. Filter fragments must explicitly authorize continuation; a zero fragment denies. Register interceptors on the **rendered model**, not the provider query. Filters run once per request or subscription. Guard verdicts: `Allow` delivers, `Suppress` skips this emission, `DenyAndTerminate` ends the subscription with an unauthorized result. The live health feed at `/.cratis/queries/health` is opt-in through `arc.Options{QueryHealth: &arc.QueryHealthOptions{Roles: []string{"Operations"}}}`.

## Run a query in process

```go
pipeline := app.Queries()
result, err := queries.Perform[[]ParkingPermit](ctx, pipeline, "ParkingPermit.All", queries.Request{})
if err != nil {
    return err
}
if !result.IsSuccess() {
    return handleVerdict(result.Details()) // application policy
}
permits, present := result.Data()
```

Handle the Go error before reading the result, then check `result.IsSuccess()`. `Details()` supplies `CorrelationID`, `Paging`, validation findings and exception details. Distinguish `IsAuthorized()`, `IsValid()`, `HasExceptions()` and `IsReady()` before using data. `!present` means no data; an empty slice is an empty result. `queries.Subscribe` does the same for an observable query and calls a delivery function per result. `queries.RequestFor(args, parameters)` builds a typed request. Do not start a listener to exercise this boundary.

For an observable query, `queries.Perform` returns the current snapshot, or a result with `IsReady()` false when nothing has been emitted yet. Build the request with `request.WithWait(queries.WaitOptions{ForFirstResult: true, Timeout: 5 * time.Second})` to wait for the first value instead (a zero timeout means 30 seconds, capped by the host's maximum wait).

A custom collection source that computes its own differences can use `queries.ComputeChanges(previous, current)`: it returns the added, replaced and removed items, comparing by the exported `ID`/`Id` member and treating a nil `previous` as all-added. Registered collection queries do this automatically.

## Errors to react to

The result carries the caller-facing verdict; the Go error tells in-process code why. Test with `errors.Is` or `errors.As`.

| Error | Meaning and reaction |
|---|---|
| `queries.ErrUnknownQuery` | No query has that fully qualified name. |
| `*queries.ArgumentError` (`Name`, `Missing`) | A required argument is absent or malformed; the result is invalid for that member. |
| `*queries.SortingError`, `queries.ErrInvalidSorting` | Unknown sort field or direction. |
| `queries.ErrMalformedRequest` (`*queries.ReadError`) | The request syntax could not be read (400 over HTTP). |
| `queries.ErrResponseType` | The registered result type is not the requested `R`, or a guard or renderer returned another shape. Fix the call or registration. |
| `*queries.RegistrationError`, `ErrInvalidRegistration`, `ErrDuplicate`, `ErrMissingPerformer`, `ErrFrozen` | Registration is wrong, repeated, has no performer, or came after `Build`. Setup fails. |
| `*queries.WaitTimeoutError` | No first value within the wait budget (408 over HTTP); also matches `context.DeadlineExceeded`. |
| `queries.ErrCompletedWithoutResult` | The source completed before emitting anything. |
| `queries.ErrObservationCapacity`, `ErrBaselineCapacity` | The configured limit on live observations or retained collection baselines is reached; raise the budget or shed load. |
| `queries.ErrObservationsStopping` | The application is shutting down. |
| `queries.ErrUnsupportedObservable` | An observable query was called through a borrowed-scope snapshot call, or `Subscribe` was called on a query that is not observable. |
| `observable.ErrOverflow` (`*observable.PublishError`) | A slow subscriber's buffer filled and that subscriber was terminated; the publish may have reached the others, so do not blindly republish. |
| `observable.ErrClosed` | Publish or subscribe after the subject was closed. |

## Not supported in this SDK

- Automatic discovery of query methods at runtime; every query is registered, by hand or by `arc-gen` adapters.
- An availability filter and row narrowing as separate mechanisms; use an ordinary filter for availability (do not misreport downtime as denial), an authorization filter for admission, and filter rows in the performer or renderer.
- No calendar-boundary DSL or generic watched-model/topic annotation: schedule a cancellation-aware producer, or publish fresh values from the actual change source. For MongoDB use the integration instead.
- No general reflection-based binding of nested objects or dictionaries: declare flat typed parameters or own the input contract with a custom reader.
- No automatic Chronicle release or model watch from an Arc declaration: use the owning provider for a keyed read, or explicitly release Chronicle-owned MongoDB documents before returning them. Do not treat projection progress as proof of authorization.

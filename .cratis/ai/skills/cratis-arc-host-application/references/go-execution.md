# Go: operation resources, dependencies and lifetime

Arc needs no container. Construct collaborators in `main` and hand them to operations through closures and factories; that is the default. Read on when an operation needs resources opened and closed per call, when the service already uses the Fundamentals dependency-injection container, or when code outside a request must run under an explicit identity.

Every command, query and observation runs in an `*execution.Scope`. The scope captures the caller's principal and tenant, owns per-operation resources and closes them when the operation's callbacks have finished. It is neither an authorization verdict nor a transaction.

## Per-operation resources

| `arc.Options` field | Use |
|---|---|
| neither (default) | Collaborators captured by closures; nothing to open or close. |
| `OpenResources: func(ctx) (execution.Resources, error)` | Open a holder per operation. A holder is any value with `Close(context.Context) error`. |
| `ScopeFactory: provider` | Open a dependency-injection scope per operation. Mutually exclusive with `OpenResources`. |
| `DependencyCatalog: provider` | Lets `Build` check the dependency keys that registrations declare. It checks declarations, not runtime resolution. |
| `CleanupTimeout` | Budget for closing resources after an operation (defaults to 30 seconds). |

Inside a factory or callback that receives the scope:

```go
holder, err := execution.ResourcesAs[*requestResources](ctx, scope) // typed holder from OpenResources
service, err := execution.Resolve[*Dispatcher](ctx, scope)          // from a ScopeFactory
```

- Resources are borrowed for the operation. Never close the holder, and never retain it, the scope or a resolved value beyond the callback.
- `execution.Resolve` on a scope without dependency injection returns `execution.ErrNoResolver`. Dependency keys are exact: a registered concrete type does not satisfy its interfaces.
- Changing the principal or tenant on the context mid-operation invalidates the scope (`execution.ErrIdentityChanged`); changing the correlation ID does not.
- With the Fundamentals default container, build the provider with `registry.Build(container.WithContextGuard(execution.ContextGuard()))` so scoped dependencies cannot be reached under another principal or tenant. Keep request-specific dependencies in scoped registrations, never singletons.

## Run work outside a request

Background work has no ingress to establish identity, so state it explicitly. To run a registered command or query from a worker, install the metadata and use the application's pipelines:

```go
ctx, err := execution.NewContext(ctx, execution.Metadata{
    Principal: identity.System("Dispatcher"),
    Tenant:    tenant,
})
result, err := app.Commands().Execute(ctx, ReleaseParcels{})
```

A zero `CorrelationID` or `ReceivedAt` is generated. `identity.System(roles...)` is an authenticated principal carrying only the roles given; it bypasses nothing. `execution.Capture(ctx)` copies the metadata of the current operation to hand to later work; it copies neither dependencies nor cancellation.

For work that is not a registered operation but needs the same resource ownership:

```go
err := execution.RunWithResources(ctx, execution.ResourcesFrom(provider),
    execution.Metadata{Principal: identity.System("Dispatcher")}, 0,
    func(ctx context.Context, scope *execution.Scope) error {
        sweeper, err := execution.Resolve[*Sweeper](ctx, scope)
        if err != nil { return err }
        return sweeper.Run(ctx)
    })
```

It runs synchronously, closes the resources after the callback (the `0` selects the default cleanup budget) and returns callback, panic and cleanup errors joined. Pass a plain `OpenResources` function instead of `ResourcesFrom(provider)` when not using a container.

## Application lifetime

| State | Entered by | Calls through `app.Commands()` / `app.Queries()` and HTTP |
|---|---|---|
| Built | `Build` | Fail with `arc.ErrNotStarted`. |
| Running | `Start`, `Run` or `Serve` | Admitted. |
| Stopping | `Shutdown`, or the context of `Run`/`Serve` ending | Fail with `arc.ErrShuttingDown`; admitted work drains. |
| Stopped | Drain and lifecycle `Stop` hooks finished | Fail with `arc.ErrStopped`. No restart. |

- Concurrent `Start` calls join one attempt. A failed start rolls back the hooks already started and is terminal.
- Shutdown order: stop admitting, cancel and join live observations and hub connections, drain requests, then run lifecycle `Stop` hooks in reverse registration order.
- When the `Shutdown` context expires first, `Shutdown` returns the context error and the application stays Stopping. Nothing was disposed; call `Shutdown` again with a fresh budget to finish joining.
- A lifecycle participant must honour its context and join the goroutines it started.

## Errors to react to

Test with `errors.Is` or `errors.As`.

| Error | Meaning and reaction |
|---|---|
| `*arc.ConfigurationError` (`Component`, `Name`, `Cause`) | A registration or `Build` failed; names what is wrong. Fix the composition. |
| `arc.ErrInvalidOptions` | An option or registration argument is invalid. |
| `arc.ErrFrozen` | Registration after `Build`. Register everything first. |
| `arc.ErrRouteConflict` | Two endpoints, or an endpoint and a `Handle` pattern, claim the same route. |
| `arc.ErrAuthenticationSetup` | Discovery requires authentication but no authentication handler is configured. |
| `arc.ErrSchemaUnavailable` | `Build` cannot derive a discovery schema for an exposed type: an interface, a recursive graph or a type with a custom JSON or text codec. Before `Build`, call `arc.RegisterSchema[T](builder, json.RawMessage(`{"type":"string"}`))` with a JSON schema object for that exact type. |
| `arc.ErrAlreadyServing` | `Run` or `Serve` was called twice. |
| `*execution.PanicError` | An application callback panicked. The client sees a generic failure; `Value` and `Stack` are for server logs only. |
| `execution.ErrScopeClosed`, `ErrScopeExpired` | A scope or scope view was used after its operation or callback ended: something retained it. |
| `execution.ErrScopeJoinPending` (`*execution.PendingScopeError`) | Edge case: resource cleanup outlived its budget. Keep the scope from `Scope()` and call `Close` again with a fresh budget. |

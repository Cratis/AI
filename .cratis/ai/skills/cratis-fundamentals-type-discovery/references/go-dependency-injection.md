# Dependency injection in Go

## Contents

- When to use it
- Default: register, build, scope, resolve
- Lifetime and ownership
- Binding helpers
- Interface forwarding
- Scopes and shutdown
- Context guards
- Errors
- Use it from Arc and Chronicle
- Generated registrations and diagnostics
- Edge cases
- Not supported

Names such as `Title`, `Report`, `Store` and `SQLStore` are illustrative.

## When to use it

Plain constructors called from composition code are the default in Go, and nothing in Cratis requires a container. Use the Fundamentals container only when services need shared lifetimes (one per application, one per operation), a validated dependency graph and coordinated cleanup.

- Contracts and helpers: `github.com/cratis/fundamentals.go/dependencyinjection`, imported as `di`.
- The container: `github.com/cratis/fundamentals.go/dependencyinjection/container`.

## Default: register, build, scope, resolve

```go
type Title string
type Report struct{ title Title }

func NewReport(_ context.Context, title Title) (*Report, error) {
	return &Report{title: title}, nil
}

func run(ctx context.Context) error {
	var registry container.Registry // the zero value is ready
	if err := di.BindValue(&registry, Title("Quarterly report")); err != nil {
		return err
	}
	if err := di.BindFunc1(&registry, di.Scoped, NewReport); err != nil {
		return err
	}
	provider, err := registry.Build()
	if err != nil {
		return err
	}
	scope, err := provider.NewScope(ctx)
	if err != nil {
		return errors.Join(err, provider.Close(context.Background()))
	}
	report, resolveErr := di.Resolve[*Report](ctx, scope)
	// use report when resolveErr == nil
	_ = report
	return errors.Join(resolveErr, scope.Close(context.Background()), provider.Close(context.Background()))
}
```

- A service is identified by its **exact** Go type: `Report` and `*Report` are different keys, and an interface is found only when that interface itself is registered. Nothing is matched by assignability.
- `Build` runs no constructors. It fails on a missing dependency, a cycle, or a singleton that reaches a scoped service (also through a transient). A successful `Build` freezes the registry; after a failed one, fix the registrations and build again.
- Registering one key twice fails; the last registration never wins.
- A provider has no `Resolve`: always resolve from a scope. Values resolved from a scope are borrowed from the container; never close them yourself.

## Lifetime and ownership

| Lifetime | Instances | Closed by |
| --- | --- | --- |
| `di.Singleton` | One per provider | The provider |
| `di.Scoped` | One per scope | The scope |
| `di.Transient` | A new one per resolution | The scope, or the provider when a singleton depends on it |

Ownership is chosen separately through the helper: an owned result is closed by the container, a borrowed one never is. Cleanup calls `Close(context.Context) error` when the value has it, otherwise `io.Closer`'s `Close`. A failed construction is not cached, so a later resolution retries.

## Binding helpers

| Helper | Use |
| --- | --- |
| `di.BindFunc1` to `di.BindFunc4(&registry, lifetime, constructor)` | Default. The constructor is `func(context.Context, A1, ...) (T, error)`; its parameter types are the dependencies. The result is owned. |
| `di.BindValue(&registry, value)` | An existing value as a borrowed singleton, for configuration and externally owned clients. A nil value fails. |
| `di.Bind(&registry, lifetime, factory, deps...)` | No dependencies, more than four, or custom wiring. `factory` is `func(context.Context, di.Resolver) (T, error)`; list every dependency as `di.KeyFor[A]()`. The result is owned. |
| `di.BindBorrowedFunc1` to `di.BindBorrowedFunc4`, `di.BindBorrowed` | The same shapes, with a result the container never closes. |

- A constructor without a context parameter or an error result needs a small wrapping function.
- Inside a `di.Bind` factory, resolve with `di.Resolve[A](ctx, resolver)`. The resolver only resolves the declared dependencies, expires when the factory returns and rejects overlapping calls: do not keep it or share it between goroutines.
- A factory must return a non-nil value of exactly the key's type, or an error.

## Interface forwarding

To expose an owned concrete service through an interface, register the concrete type as owned and the interface as borrowed with the same lifetime. Both keys then share one instance, and it is closed once:

```go
err := di.BindFunc1(&registry, di.Scoped, NewSQLStore) // returns *SQLStore
err = di.BindBorrowedFunc1(&registry, di.Scoped,
	func(_ context.Context, store *SQLStore) (Store, error) { return store, nil })
```

Never register the same instance as owned under two keys: it would be closed twice. Forwarding a transient creates a new concrete instance per resolution.

## Scopes and shutdown

- Open one scope for each unit of work (a request, a message), pass it explicitly and close it when the work has finished. There is no provider or resolver in `context.Context`.
- For a service that lives as long as the application, bind it as a singleton, resolve it from a short-lived startup scope and close that scope. The instance stays valid until the provider closes.
- A service that must open scopes from its own methods takes a `di.ScopeFactory` dependency; call `registry.BindScopeFactory()` before `Build` to make it available. Use it only after construction, never inside a constructor or factory: there it hides the dependency from `Build`'s cycle and captive-lifetime checks and can deadlock. Never keep a value resolved from such a scope beyond the scope.
- Closing stops new resolutions and waits for running ones, not for application work: stop and join your own goroutines first. A scope closes its values in reverse creation order. `provider.Close` closes outstanding scopes, then singletons, and returns all cleanup errors joined.
- `Close` accepts its own context, so pass one that is not already canceled. If that context is canceled or expires before cleanup starts, `Close` returns the context error, the scope or provider already refuses new resolutions, and cleanup is still pending: call `Close` again with a live context. Once cleanup has run, closing again returns its result without repeating it.

## Context guards

`registry.Build(container.WithContextGuard(capture))` binds a scope to the operation that opened it. `capture` is a `di.CaptureContext`: `func(context.Context) (di.ContextCheck, error)`. It runs at `NewScope`, reads immutable metadata such as the tenant from the context, and returns a `func(context.Context) error` that runs before every resolution from that scope. A rejection is `di.ErrContextMismatch`. Do not keep the context in the guard.

Singleton construction receives a context with all values hidden (deadline and cancellation kept), so a singleton cannot capture request data.

## Errors

Match with `errors.Is`; `errors.As` into `*di.Error` gives `Operation`, `Key`, `Path`, `Kind`, `Cause` and `Panic`. Never match the message text.

| Error | Meaning and fix |
| --- | --- |
| `di.ErrInvalidRegistration`, `di.ErrDuplicate` | Wrong or repeated registration: fix the wiring. |
| `container.ErrFrozen` | Registering after a successful `Build`: use a new registry. |
| `di.ErrMissing`, `di.ErrCycle`, `di.ErrCaptiveLifetime` | `Build` rejected the graph: register the missing key, break the cycle, or stop a singleton depending on a scoped service. `ErrMissing` also comes from resolving an unregistered key. |
| `di.ErrUndeclaredDependency` | A factory resolved a key it did not declare: add it to `deps`, or use a `BindFunc` helper. |
| `di.ErrResolverExpired`, `di.ErrConcurrentFactoryUse` | A factory's resolver was kept or used concurrently. |
| `di.ErrNilValue`, `di.ErrWrongType` | A factory or resolver returned nil or another type than the key. |
| `di.ErrFactoryFailed` | The constructor returned an error; the cause is preserved, and a later resolution retries. |
| `di.ErrInvalidScope`, `di.ErrClosed` | A nil, foreign or closed scope: open a new scope. |
| `di.ErrContextMismatch` | A context guard rejected the caller's context. |
| `di.ErrCallbackPanicked` | A factory, guard or closer panicked; `Panic` holds the value. |

A canceled or expired context surfaces as `context.Canceled` or `context.DeadlineExceeded`, possibly joined with or wrapped in other errors when it happens during construction: test with `errors.Is(err, context.Canceled)`, never with `==`.

## Use it from Arc and Chronicle

- **Arc:** pass the provider as `ScopeFactory` in `arc.Options`; Arc opens one scope per operation. See `cratis-arc-host-application`.
- **Chronicle:** pass it with `services.WithServices(provider)` from `github.com/cratis/chronicle.go/services` when creating the client; Chronicle then constructs reactors from a scope. See `cratis-chronicle-react-to-fact`.
- Shut down in this order: the Arc application and the Chronicle client first, then `provider.Close`.

## Generated registrations and diagnostics

Arc's generator can write the registrations from `NewX` constructors, with `//cratis:singleton`, `//cratis:scoped` and `//cratis:ignore-convention` on the **type's** doc comment (no directive means transient). Setup is in `cratis-arc-generate-proxies`. It reports these codes; any error produces no registrations at all:

| Code | Meaning | Fix |
| --- | --- | --- |
| BT001 | Invalid input or configuration. | Correct the configuration. |
| BT002 | Unknown, malformed or misplaced directive. | Put a correctly spelled directive on the type's own doc comment. |
| BT003 | Repeated or conflicting lifetime policies for one type. | Keep one. |
| BT004 | No supported constructor for a requested key. | Add a package-level `NewX` for the type. |
| BT005 | Two constructors for one exact key. | Keep one constructor per key. |
| BT006 | Unsupported constructor signature. | Return a named type or a pointer to one, optionally with `error`; take an optional leading `context.Context`; no generics, variadics or extra results. |
| BT007 | The generated package cannot name a declaration. | Export it, or generate into a package that can reach it. |
| BT008 | Invalid interface pairing. | Pair a named interface with a type that implements it. |
| BT009 | Several implementations fit one interface. | Pair the interface explicitly. |
| BT010 | Duplicate binding. | Remove one, or declare the existing key deliberately. |
| BT011 | A dependency has no registration (information; an error when all dependencies are required). | Register it, or declare it as existing. |
| BT012 | A scalar configuration value such as `string` has no provider. | Register it with `di.BindValue` before the generated registrations and declare it as existing. |
| BT013 | Information: an existing registration was kept and nothing generated for it. | None. |

## Edge cases

- **Your own container:** implement `di.ScopeFactory` (`NewScope(ctx) (di.Scope, error)`), where a `di.Scope` has `Resolve(ctx, di.Key) (any, error)` and `Close(ctx) error`. Arc and Chronicle accept it, and `di.Resolve[T]` validates what it returns. Optionally implement `di.Catalog` (`Contains(di.Key) bool`) so missing services are reported at startup, not at first use.
- **An application that uses `fx`, `dig` or `samber/do`:** Fundamentals publishes no adapter module for another container. Its repository holds example recipes for these three, which are unpublished: copy the pattern into the application and never add the recipes module as a dependency.
  - **`fx` (prefer this):** keep the Fundamentals container and let `fx` own only its shutdown. Give `fx.Provide` a constructor that takes `fx.Lifecycle` and the configured `*container.Registry`, and returns `(di.Provider, error)`. It calls `registry.Build` with every option the application needs, including `container.WithContextGuard(capture)` when scopes are guarded (a bare `registry.Build()` drops the guard without an error), returns the build error before touching the lifecycle, and only then appends `fx.Hook{OnStop: provider.Close}` and returns the provider. Lifetimes, ownership and cleanup stay as this reference describes. Resolve services from an `OnStart` hook, never while `fx` constructs its graph, and append the hooks that use those services after the provider's hook, so they stop before the provider closes.
  - **`dig` or `samber/do` as the engine:** each bridge creates its own, separate `dig` container or `do` injector and resolves only the bindings passed to it. Copying a recipe does not expose what the application has already registered in its own container: pass the bridge a binding only for a service that outlives the bridge. The bridges accept only borrowed singletons, built with `di.NewBinding(di.Singleton, di.Borrowed, factory, deps...)`, and reject owned, scoped and transient bindings. They never close a resource: cleanup stays with whoever already owns the service, after everything that resolves from the bridge has stopped, so never close a forwarded service a second time. They have no context guards. Such a bridge passes `ditest.RunResolver` only, not `ditest.RunProvider`. When services need scopes, ownership or cleanup, host the Fundamentals container instead.
- **Checking a registration:** the registry and the provider implement `Contains(di.KeyFor[T]())`. `key, err := di.KeyOf(reflectType)` builds a key from a runtime type.
- **Verifying a custom provider:** in a `_test.go` file, run `ditest.RunProvider` and `ditest.RunDeclaredGraph` from `github.com/cratis/fundamentals.go/dependencyinjection/ditest` with a function that builds your provider from a `ditest.Config`. `ditest.RunResolver` checks lookup only.
- **Writing a generator:** `dependencyinjection/bindingtypes` plans registrations from type-checked packages (`ReadDirectives`, `Analyze(pkgs, Config) Plan`) without running code or writing files. An application uses Arc's generator, which is built on it.

## Not supported

Runtime scanning for implementations, injecting a slice of all implementations, named or keyed services, open-generic registration, replacing a registration, field injection, resolving from the provider itself, and injecting the current scope or provider. Build a set of implementations explicitly, as the main Go reference shows.

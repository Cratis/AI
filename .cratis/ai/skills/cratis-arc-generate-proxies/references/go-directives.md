# Go: generator directives, dependencies and the declaration checker

Use this as the catalog once the generation workflow in [the Go generation reference](go.md) is running. Manual registration through `commands.Register` and `queries.Register` stays fully supported; a directive only tells `arc-gen` to write that registration.

`arc-gen` writes one `zz_arc_generated.go` per selected artifact package. It holds `RegisterArtifacts(builder *arc.Builder, bindings ...ArcBindings) error`: call it for each package from the composition package before `builder.Build()`. Never edit the file; old output is hidden during analysis, so handwritten code in a selected package must compile without generated symbols. The same command works in a `//go:generate` line.

## Directive catalog

Directives are line comments in the declaration's doc comment. Options are whitespace-separated `key=value` tokens whose values contain no whitespace. An unknown directive or option, a duplicate, or a misplaced directive fails generation with a file, line and column.

| Directive | On | Options and effect |
|---|---|---|
| `//arc:namespace Dispatch.Yard` | Package doc | One logical namespace for the package. Import paths and folders never decide public identity. |
| `//arc:command` | Named struct with `Handle` | `name`, `path`, `block-on` (`unknown`, `information`, `warning`, `error`), `response` (`value` or `none`, to disambiguate the client payload). |
| `//arc:readmodel` | Named struct | `name`, `path`. Exported value-receiver methods returning the model, a slice or a page of it, or an observable source of those, become its queries. |
| `//arc:query` | Method or function | `model` (owner, required for a top-level function), `name`, `path`, `http` (`GET` or `QUERY`). `path=` disables a model-level path override. |
| `//arc:model` | Named struct | `name`. Publishes a type the contract would not otherwise reach. |
| `//arc:enum` | Named integer type | `name`, `flags`, `members`, `parse=int32`; see the Go wire reference of `cratis-arc-declare-command`. |
| `//arc:derived` | Named struct | `interface`, `id`, `base`: a concrete type of a polymorphic field; same reference. |
| `//arc:authorize` | Command, read model or query | Optional `roles=A,B` (any of) and `policy=Name`. Bare means signed in. Repeated directives must all pass. On a query it replaces the model's rule. |
| `//arc:allow-anonymous` | Command, read model or query | Public. Cannot be combined with `authorize` on the same declaration. |
| `//arc:exclude-from-discovery` | Command, read model or query | Hides it from discovery documents only; the endpoint still runs and is still authorized. |
| `//arc:validator` | Struct, or constructor function | Registers a typed validator; `concept=true` for a concept leaf. See `cratis-arc-validate-command`. |
| `//arc:policy name=N` | Struct, or constructor function | Registers the named policy that `authorize policy=N` refers to; `evaluates-anonymous=true` lets anonymous callers reach it. See `cratis-arc-authorize-request`. |
| `//arc:ignore` | Type, method or function | Excludes it from discovery and checks. Combines with nothing. Not an authorization bypass. |

For `validator` and `policy`: a struct registers its zero value as one shared instance, which must be safe for concurrent use; a constructor is called per evaluation and may return `T` or `(T, error)`. The type needs the exact `Validate(context.Context, T) ([]validation.Result, error)` or `Authorize(context.Context, authorization.Context) (authorization.Decision, error)` method. A package holding only validators or policies generates nothing and is rejected: register those by hand. The generator does not check that a named policy exists; `Build` does.

## Method dependencies

In a generated command, `Handle` and `Provide` parameters after the context (and after the prepared value) are dependencies. In a generated query the first ordinary parameter is the caller's arguments and the rest are dependencies. Supply them one of two ways:

| Way | How |
|---|---|
| Callbacks (default, no container) | Fill the generated `ArcBindings` struct: one `Resolve<Type>` callback per dependency type, each returning the value for the operation. Pass it to `RegisterArtifacts(builder, bindings)`. |
| Scope factory | Set `ScopeFactory` in `arc.Options` to a dependency-injection provider and call `RegisterArtifacts(builder)`. A nil callback resolves the exact type from the operation scope, and `Build` fails early when the provider's catalog lacks it. |

Callbacks may run concurrently and must not retain the operation scope. `Provide` dependencies resolve only during preparation, `Handle` dependencies only after preparation is accepted, query dependencies after authorization and argument validation. Nothing resolves for a denied, invalid or validate-only call.

## Generate service registrations from constructors

Edge case, for a service that uses the Fundamentals dependency-injection container: `-bindings-config bindings.json` adds `RegisterServices(registrar)` to one owner package, generated from ordinary package-level `NewX` constructors in the selected packages.

```json
{
  "formatVersion": 1,
  "package": "example.org/dispatch/features/bays",
  "interfaces": [{"service": "Allocator", "implementation": "*LocalAllocator"}],
  "existing": [{"key": "*Clock", "lifetime": "singleton"}],
  "requireAllDependencies": true
}
```

- A constructor returns `T` or `*T`, optionally with `error`, may take one leading `context.Context`, and its other parameters are exact dependency keys. Generic and variadic constructors are rejected, as are two constructors for one key.
- Lifetime is transient unless the type's doc comment carries `//cratis:singleton` or `//cratis:scoped`; `//cratis:ignore-convention` skips the type.
- `interfaces` pairs a service interface with its implementation explicitly. `"matchIFoo": true` instead pairs `IFoo` with `Foo` in the same package; it is off by default.
- `existing` attests that composition already registers that exact key with that lifetime; register those before calling `RegisterServices`. For a key that another owner also registers, add `"duplicates": "keepExisting"`.
- Compose in this order: register existing values, `RegisterServices(registry)`, build the provider, `arc.NewBuilder(arc.Options{ScopeFactory: provider})`, then `RegisterArtifacts(builder)`. Shut the application down before closing the provider.

## Check declarations with `arc-vet`

A declaration can compile and still not be discoverable. `arc-vet` reports such mistakes without running application code or writing files. Build it from the same tools module as `arc-gen` (`go build -o arc-vet ./cmd/arc-vet`), then run it in the application module: `arc-vet ./...`, with `-json` for machine-readable output. The module must type-check; run it once per supported build-tag, GOOS and GOARCH configuration. It complements `arc-gen -check` and never fixes anything.

| Code | Meaning | Fix |
|---|---|---|
| ARC0001 | A query has an invalid result signature or does not return its owning model's shape. | Return `(result, error)` with the model, a slice, a page or an observable source of it. |
| ARC0002 | A struct with data and a `Handle` method is neither marked nor registered in its package. | Add `//arc:command`, register it with `commands.Register`, or mark it `//arc:ignore` when it is registered from another package. |
| ARC0003 | `Handle` for a command is declared on another type. | Move it onto the command. |
| ARC0004 | A marked command has no exported `Handle` of its own. | Declare it directly; promoted and lowercase methods do not count. |
| ARC0005 | `Provide` returns a value no `Handle` parameter takes by exact type. | Add the parameter, or return a control-only result. |
| ARC0006 | `Handle`, `Provide` or a validator constructor takes a read model by value. | Decide how absence is handled; a missing instance otherwise fails the operation. |
| ARC0014 | A generic function or generic-receiver method is a query. | Use a concrete declaration, or ignore the helper. |
| ARC0015 | A query converts a primitive argument field to a concept. | Declare the field as the concept. |
| ARC0019 | One declaration has both `allow-anonymous` and `authorize`. | Keep one. A query overriding its model's rule is fine. |
| ARCCHR0041 | Code writes a Chronicle-backed read model through the MongoDB driver. | Append events instead. Name models registered in an unimported package with `-arcreadmodelwrites.models=path.Type`. |

# Go: configure the Chronicle integration and react to commit outcomes

Read this after a command returns events (see [the Go command reference](go.md)) and the adapter must be configured beyond its store name, a command must read a Chronicle read model, or server code must react to a failed commit. `sdk` is `github.com/cratis/arc.go/integrations/chronicle/sdk`; `chronicle` in error names below is the Arc integration package `github.com/cratis/arc.go/integrations/chronicle`.

## Adapter configuration

`adapter, err := sdk.New(client, sdk.Config{Store: "shipping"})` is the default; only `Store` is required.

| `sdk.Config` field | Default | Use |
|---|---|---|
| `Store` | required | The event store every command of this host writes to. |
| `Namespace func(tenancy.ID) (Namespace, error)` | Unset or default tenant maps to `Default`; any other tenant keeps its exact value | Map the already-authorized tenant to a Chronicle namespace. Selecting a namespace grants no tenant membership. |
| `Actor func(identity.Principal) Actor` | Subject and display name from the principal; anonymous becomes the unknown actor | Supply a trusted user name for the audit identity. |
| `Audit func(commands.CommandContext) map[string]string` | Command input is not audited | Add approved, non-personal scalar values to the command's causation. Values are truncated at 1024 characters. |
| `StartupNamespaces` | none | Namespaces that `adapter.Start(ctx)` connects and registers. |
| `OwnClient` | `false` (client is borrowed) | `true` makes `adapter.Close()` close the client. Nothing closes it automatically. |
| `Logger` | none | Integration diagnostics. |

Order: build the client, `sdk.New`, `ConfigureCommand` and read-model bindings, `adapter.Install(builder)`, register commands, `Build`, `app.Start`, then `adapter.Start(ctx)`; serve HTTP only after it succeeds. Construction and `Build` do no network I/O. At shutdown stop producers and observers, `app.Shutdown`, `adapter.Close()`, then close the client and any provider.

## Read a Chronicle read model in a command

Register the model with the Chronicle client, then bind its handle before `Install`: `sdk.BindReadModel(adapter, parcels)`. Use `sdk.BindExternalReadModel` only to assert that something other than this store's projections and reducers produces the model. The command then reads it with `commands.RequireReadModel`, `ReadModelOrNil` or `ResolveReadModel`, keyed by the command key.

- A missing or blank key fails even an optional read. A valid key with no instance gives nil for the optional forms and a `dependencyUnavailable` finding for the required one.
- A read is cached for the command, including absence, and shared by `Provide` and `Handle`; nested commands read again.
- A projected model can lag behind the log. When the decision must hold at commit, use a protected decision read or an aggregate, not this read.

## When the commit fails

Staged events commit once, after the root command and its nested commands succeed. A failed handler, nested command or validation rolls the staged work back. There is no automatic retry of a commit, handler or aggregate.

| What happened | What the caller sees | Server side |
|---|---|---|
| A store constraint rejected the batch | A `constraintViolation` finding naming the constraint and, when known, the member | `*chronicle.CommitError` with the raw violations in `Result` |
| A concurrency expectation failed | A `concurrencyViolation` finding carrying the event source, expected and actual sequence number | same |
| The store could not confirm the outcome | A failed result without response | `errors.Is(err, chronicle.ErrUnknownOutcome)`; `result.Completion()` reports the disposition. Reconcile before resubmitting: the events may have been persisted. |
| An event type was not registered | The command fails before append | `chronicle.ErrNotRegistered` |

Store findings always block; a caller's severity allowance does not weaken them. A direct append through the Chronicle client inside a handler is immediate and is not undone by a later failure: build the client with `chronicle.WithAppendOriginResolver(sdk.ResolveAppendOrigin)` so a rejected direct append fails the command, pass the handler's own context to the append, and still inspect every append result.

## Other errors to react to

| `errors.Is` target | Meaning |
|---|---|
| `chronicle.ErrInvalid` | Invalid configuration, route, tag or event value. |
| `chronicle.ErrClosed` | The command's transaction already completed (for example after an early aggregate commit). |
| `chronicle.ErrMismatch` | Store, namespace or actor changed within one command. |
| `chronicle.ErrConcurrent` | The same command's transaction was used from two goroutines. |
| `chronicle.ErrUnsupported` | The installed adapter lacks the capability asked for. |
| `*chronicle.CommandFailure` | A command executed from a reactor failed; delivery fails with it. |

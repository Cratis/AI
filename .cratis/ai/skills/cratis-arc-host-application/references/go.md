# Host Arc in Go

In a Go module, run `go get github.com/cratis/arc.go` with a toolchain compatible with the module's `go` directive. No container, generator or Chronicle client is needed for an explicitly registered model-bound command. Put this in the service package; call `run` with a context canceled on process shutdown (for example from `signal.NotifyContext`).

```go
import (
    "context"
    arc "github.com/cratis/arc.go"
    "github.com/cratis/arc.go/commands"
)

type Greet struct { Name string `json:"name"` }
func (c Greet) Handle(context.Context) (string, error) { return "Hello, " + c.Name, nil }

func run(ctx context.Context) error {
    b, err := arc.NewBuilder(arc.Options{})
    if err != nil { return err }
    if err := commands.Register[Greet](b, commands.Handle(Greet.Handle)); err != nil { return err }
    app, err := b.Build()
    if err != nil { return err }
    return app.Run(ctx, "127.0.0.1:8080")
}
```

POST `{"name":"Ari"}` as `application/json` to `/api/greet`; check `response` is `Hello, Ari`. The empty default logical `Namespace` is not inferred from an import path. `app.Endpoints()` gives the resolved table. Register only the desired commands, read models and queries; there is no runtime directory scan. When using generated adapters, register them before Build. For proxy-only generation call `b.ExpectGeneratedEndpoints(profile, endpoints)` with the generated expectations; Build checks these against the final catalog. Propagate all composition errors.

## Choose the lifetime owner

- `app.Serve(ctx, listener)` transfers ownership of an existing listener (including cleanup on startup failure); `Run` opens one. Neither installs signal handlers.
- Embedded: call `app.Start(ctx)` before mounting `app` as an `http.Handler`; preserve the original URL and permit WebSocket upgrades and SSE flushing. Do not also call Run. Start `server.Shutdown(httpCtx)` and `app.Shutdown(arcCtx)` concurrently with fresh bounded contexts and wait for both: HTTP shutdown can otherwise wait on live Arc streams.
- In-process only: Start without a listener, then use `app.Commands().Execute(ctx, Greet{Name:"Ari"})` or `app.Queries().Perform(ctx, name, request)` and Shutdown. Direct and HTTP operations share lifecycle admission.
- Use `b.AddLifecycle("worker", worker)` for owned work: Start in registration order, Stop in reverse after draining. Borrowed clients are not automatically closed. Do not restart a stopped application.
- For Chronicle, configure the separate `github.com/cratis/arc.go/integrations/chronicle` module, create the integration with `chronicle.New(options)` (import alias `chronicle`), then `integration.Install(b)` before Build. Installation is not client startup; explicitly own `integration.Start(ctx)` and `integration.Close()` where needed. For connection setup use `cratis-chronicle-connect-application`.
- For MongoDB use the separate `integrations/mongodb` module: `mongodb.NewCollection[Parcel](client, mongodb.CollectionOptions{Database:"dispatch", Name:"parcels"})`. Supply the resulting dependency to the operations that need it, not a global connection string in Arc options. See `cratis-arc-connect-storage`.

## Configure the service

Read [Go composition and transport options](go-options.md) before changing routes, trust, discovery exposure, resource ownership or budgets. Read [Go: mount Arc in an existing HTTP host](go-embed.md) before mounting on Chi, Gin or Echo, serving a browser frontend from another origin or joining a caller's trace. Read [Go: operation resources, dependencies and lifetime](go-execution.md) for per-operation resources, dependency injection, background work under an explicit identity, lifecycle states and the host's error types. Options are set before NewBuilder; slices/configuration values are copied, collaborators are borrowed and must be concurrency-safe. The application loads its own environment/files.

## Not supported in this SDK

- No built-in controller discovery, port/prefix endpoint groups or static-site configuration. Compose separate native listeners/muxes for isolation. For a co-hosted frontend use `b.Handle("/", site)` with a trusted `http.Handler`; serve only intended files, explicitly allow well-known paths, disable listings and limit SPA fallback to browser navigation outside API and reserved routes.
- No hosted OpenAPI dialect/explorer label options or event model viewer. Generate an offline contract with `arc-gen -openapi-out` and serve intentionally through your own tooling.
- No signed forwarding, delegated assertion verifier, first-party session/workload/PAT store or named scheme selector. Verify credentials and delegation in trusted middleware or a handler; never infer identity from a caller-supplied header. No identity-details cookie policy or independent identity-catalog switch: protect discovery or restrict those paths at ingress.
- No global worker pool/queue/retry-delay, validation-severity ceiling or read-protection rollout/sampling configuration in `arc.Options`. Enforce admission and deadlines in the host and required policy in the operation; HTTP timeouts alone do not stop application work.
- Availability gates (audiences, suspension sources, manifest) are opt-in with `arc.Options{Availability: &availability.Options{...}}`, decided before authorization and served at `/.cratis/availability`; nil leaves everything available. Availability is not access control: still authorize each operation.
- No global serializer metadata list or calendar zone: use supported operation codecs and explicit application time zones. No relational, graph/view or MCP installation on the builder; compose external adapters or a separately secured service when needed.

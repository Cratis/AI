# Bind a Go host to its Chronicle environment

## Contents

- Prerequisites
- Configuration keys
- Create the client
- Event store and namespace
- Namespace resolution
- Refuse to start on a missing binding
- Prove the binding
- Diagnostics and safe logging
- Not supported in this SDK
- Gotchas

The Go client reads no environment variables, configuration files or orchestrator-injected connections. The host reads its own settings and passes them as a client option and store arguments. Variable names such as `APP_CHRONICLE_CONNECTION`, and the names `warehouse`, `contoso`, `fixture-probe` and `fixture-seeded`, are illustrative.

## Prerequisites

- The `github.com/cratis/chronicle.go` module (package `chronicle`), added with `go get`.
- Only for dependency-injection scopes: its `services` package and `github.com/cratis/fundamentals.go`.
- A reachable kernel. A local development kernel listens on `localhost:35000` with a self-signed certificate.

## Configuration keys

| Coordinate | Where it goes | When omitted |
| --- | --- | --- |
| Connection string | `chronicle.WithConnectionString(value)` client option | `chronicle://localhost:35000` with the public development credentials `chronicle-dev-client` / `chronicle-dev-secret` |
| Event store | the `name` argument of `client.EventStore(ctx, name, ...)` | none: a blank name fails with `chronicle.ErrInvalidConfiguration` |
| Namespace | the `chronicle.WithNamespace(ns)` store option | `chronicle.DefaultNamespace` (`Default`) |

The option is the only source; nothing else is consulted. Connection-string forms that differ per environment:

- `chronicle://kernel.example:35000`: one server. The port defaults to `35000`. IPv6 hosts use brackets: `chronicle://[::1]:35000`.
- `chronicle://a.example:35000,b.example:35000`: several servers, up to 64. The client may use any of them.
- `chronicle+srv://chronicle.example`: DNS SRV discovery from exactly one name. `?srvNameServer=host[:port]` selects the DNS server (port 53 when omitted).
- `chronicle://client-id:secret@kernel.example:35000`: OAuth client credentials. Percent-encode reserved characters; both parts are required. Without credentials the development credentials apply.
- `chronicle://localhost:35000?auth=none`: a local kernel without authentication. The `chronicle.WithNoAuthentication()` option does the same.
- `apiKey`, `disableTls`, `skipTlsValidation`, `caCertificatePath`, `certificatePath`, `loadBalancer` (`round-robin`, `random`, `least-connections`), `skipCompatibilityCheck` and `skipKeepAlive` are transport and authentication options. They belong to `cratis-chronicle-connect-application`.

Option names and boolean values are case-insensitive. Unknown options, duplicate options and conflicting authentication (any two of credentials, `auth=none` and `apiKey`) fail instead of being ignored.

## Create the client

Read the binding at startup. This path pins the kernel address; pass the environment's independently configured allowed host and port (see Refuse to start on a missing binding).

```go
import (
	"context"
	"errors"
	"os"

	chronicle "github.com/cratis/chronicle.go"
)

type binding struct {
	connection  string
	store       chronicle.StoreName
	development bool
}

func loadBinding() (binding, error) {
	b := binding{
		connection:  os.Getenv("APP_CHRONICLE_CONNECTION"),
		store:       chronicle.StoreName(os.Getenv("APP_CHRONICLE_STORE")),
		development: os.Getenv("APP_ENVIRONMENT") == "development",
	}
	if b.connection == "" || b.store == "" {
		return binding{}, errors.New("chronicle binding is incomplete")
	}
	return b, nil
}

func connect(ctx context.Context, b binding, allowedHost string, allowedPort uint16) (*chronicle.Client, error) {
	if err := checkConnection(b.connection, allowedHost, allowedPort); err != nil {
		return nil, err
	}
	options := []chronicle.ClientOption{chronicle.WithConnectionString(b.connection)}
	if b.development {
		options = append(options, chronicle.WithDevelopmentDefaults())
	}
	client, err := chronicle.Dial(ctx, options...)
	if errors.Is(err, chronicle.ErrInvalidConfiguration) {
		return nil, errors.New("chronicle binding is invalid")
	}
	if err != nil {
		return nil, errors.New("chronicle is unreachable or rejected the client")
	}
	return client, nil
}
```

- `chronicle.Dial` validates the options, authenticates, checks compatibility and completes the first keep-alive. It closes the client on failure. It does not check that the server is the intended one: a compatible kernel could accept the same credentials. Require the fixture before reporting the binding verified. Close the client with `client.Close()` at shutdown.
- `chronicle.NewClient(options...)` validates without network I/O and connects on first use. Use it only where start-up must not wait for the kernel.
- `chronicle.WithDevelopmentDefaults()` accepts the local kernel's self-signed certificate. Certificates are validated by default.
- Other client options, such as the artifact registry and TLS, go in the same list.

## Event store and namespace

```go
store, err := client.EventStore(ctx, b.store)                                       // Default namespace
contoso, err := client.EventStore(ctx, b.store, chronicle.WithNamespace("contoso")) // one tenant
```

- The first call for a store and namespace pair connects if needed, creates the store and namespace on the server when absent, and registers the client's events, read models, constraints, reactors and reducers there. It returns a cached handle; later calls for the same pair return the same handle.
- Reactors and reducers observe a namespace only after the host has obtained that namespace's handle. In a multi-tenant host, obtain each served tenant's handle at start-up, or a tenant's observers start with its first request.
- `WithNamespace` takes a nonblank name. The last one wins. It selects; it does not authorize.
- `client.EvictEventStores()` empties the handle cache, so later reconnects stop re-registering those handles. It does not stop their observers or release their resources; only closing the client does.

## Namespace resolution

The client has no per-request strategy. The host resolves the namespace from a trusted signal and passes it when it obtains the store. This is the default path for a multi-tenant host:

```go
type tenantKey struct{}

// The host's authentication middleware stores the tenant of the verified principal.
func withTenant(ctx context.Context, tenant chronicle.Namespace) context.Context {
	return context.WithValue(ctx, tenantKey{}, tenant)
}

func storeFor(ctx context.Context, client *chronicle.Client, name chronicle.StoreName) (*chronicle.EventStore, error) {
	tenant, ok := ctx.Value(tenantKey{}).(chronicle.Namespace)
	if !ok || tenant == "" {
		return nil, errors.New("tenant is missing")
	}
	return client.EventStore(ctx, name, chronicle.WithNamespace(tenant))
}
```

The example rejects a request without a tenant. Middleware must also reject unauthorized selections before storing a tenant in the context. Use `chronicle.DefaultNamespace` only on paths intended to serve shared data.

How each platform strategy maps to Go:

- **Fixed**: obtain one handle at start-up. Without `WithNamespace` it is `Default`; for one host per tenant, pass a namespace read from the host's own setting.
- **HTTP header, subdomain, authenticated claim**: read the signal in middleware and call `withTenant`. To keep parity with the other SDKs, use the header `x-cratis-tenant-id`, the claim `tenant_id`, or the first label of the request host (without its port) when the host has more than two labels. Trust a header only when a proxy sets it and strips it from callers. Reject a header that carries several comma-separated values. Validate allowed hosts before using a subdomain, and accept forwarded host information only from trusted proxies.
- **Explicit per call**: `client.EventStore(ctx, name, chronicle.WithNamespace(ns))` for background jobs, start-up seeding and administration tools.
- **Custom resolver with dependency injection**: when the host composes with Fundamentals.Go scopes, bind a store selector. It runs once per scope:

```go
import (
	"github.com/cratis/chronicle.go/services"
	"github.com/cratis/fundamentals.go/dependencyinjection"
	"github.com/cratis/fundamentals.go/dependencyinjection/container"
)

var bindings container.Registry
err := services.BindClient(&bindings, client)
err = services.BindEventStore(&bindings, func(ctx context.Context) (chronicle.StoreName, chronicle.Namespace, error) {
	tenant, ok := ctx.Value(tenantKey{}).(chronicle.Namespace)
	if !ok {
		return "", "", errors.New("tenant is missing")
	}
	return b.store, tenant, nil
})
provider, err := bindings.Build()

// Per request: one scope, resolved under that request's context.
scope, err := provider.NewScope(r.Context())
defer scope.Close(context.WithoutCancel(r.Context()))
store, err := dependencyinjection.Resolve[*chronicle.EventStore](r.Context(), scope)
```

Check every `err` as usual. The selector runs on the first resolution in a scope, with that caller's context. Its result is frozen for the scope, so open a new scope to select again. Read only trusted host metadata from the context. Do not resolve services or call the client inside the selector. A failure surfaces as `*services.SelectorError` with a fixed message. `services.BindEventLog`, `BindEventTypes`, `BindReadModels` and `BindCompliance` expose the same handle's parts in the scope. `container.WithContextGuard(capture)` passed to `Build` rejects resolution under different caller metadata. At shutdown, close the scopes, then the client, then the provider with `provider.Close(ctx)`.

- **Arc tenancy**: in an Arc.Go host, `sdk.New(client, sdk.Config{Store: b.store})` from `github.com/cratis/arc.go/integrations/chronicle/sdk` takes each command's namespace from its tenant. An unset or `Default` tenant maps to `Default`; any other tenant maps to its ID text. `Config.Namespace` (a `func(tenancy.ID) (chronicle.Namespace, error)`) replaces that mapping. `Config.StartupNamespaces` lists namespaces that the integration's `Start(ctx)` opens, which also starts their observers. See `cratis-arc-isolate-tenant` for how Arc resolves the tenant.

## Refuse to start on a missing binding

Check the value before you create the client:

```go
func checkConnection(value, allowedHost string, allowedPort uint16) error {
	if value == "" {
		return errors.New("chronicle connection string is missing")
	}
	parsed, err := chronicle.ParseConnectionString(value)
	if err != nil {
		return errors.New("chronicle connection string is invalid")
	}
	addresses := parsed.Addresses()
	if parsed.IsSRV() || len(addresses) != 1 ||
		!strings.EqualFold(addresses[0].Host, allowedHost) || addresses[0].Port != allowedPort {
		return errors.New("chronicle connection string targets an unexpected server")
	}
	return nil
}
```

- `ParseConnectionString` performs no I/O and resolves no DNS. Its errors never contain the input, but the check still uses fixed messages.
- The parser keeps the host as written, so compare it case-insensitively.
- For an intentionally multi-host or `chronicle+srv://` binding, replace the pin check before `Dial` with presence and parser validation. Require the fixture read in either path.

Where stores and tenants are provisioned before deployment, also refuse an unknown name after `Dial` and before the first `client.EventStore` call, which would otherwise create it:

```go
stores, err := client.EventStores(ctx) // stores these credentials may see
if err != nil || !slices.Contains(stores, b.store) {
	return errors.New("chronicle event store is not provisioned")
}
```

For a tenant, `store.Namespaces().List(ctx)` on any handle of the store lists all of the store's namespaces. Check that the tenant is in the list before you open its handle.

## Prove the binding

Pass the handle that the application resolved itself, from `storeFor` or a scope, under the intended tenant's context. A handle built from the expected values proves nothing.

```go
import (
	"github.com/cratis/chronicle.go/events"
	"github.com/cratis/chronicle.go/eventsequences"
)

func proveBinding(ctx context.Context, store *chronicle.EventStore, wantStore chronicle.StoreName, wantNamespace chronicle.Namespace) error {
	if store.Name() != wantStore || store.Namespace() != wantNamespace {
		return errors.New("chronicle binding resolved unexpected coordinates")
	}
	found, err := store.EventLog().ReadSource(ctx, "fixture-probe", eventsequences.SourceFilter{
		EventTypes: []events.TypeRef{{ID: "fixture-seeded", Generation: 1}},
	})
	if err != nil || len(found) == 0 {
		return errors.New("chronicle fixture event is missing")
	}
	return nil
}
```

- Done when the function returns `nil` for every tenant that matters, each run with that tenant's real signal.
- Event types match by ID across generations, but the generation must be nonzero. When the application registers the fixture type, pass its `Ref()` instead.
- `store.EventLog().HasEvents(ctx, "fixture-probe")` is a cheaper check when any event will do.
- When the fixture is missing, `client.EventStores(ctx)` and `store.Namespaces().List(ctx)` show what exists. A misspelt store or tenant appears as an extra entry.

## Diagnostics and safe logging

- The client logs nothing about the binding. Log it once at start-up: `slog.Info("chronicle binding", "server", parsed.String(), "store", store.Name(), "namespace", store.Namespace())`.
- `ConnectionString.String()` and `GoString()` render only the scheme and the addresses, for example `chronicle://kernel.example:35000`. They never show credentials or query options. `Client.String()` reveals neither endpoints nor credentials. Never log the raw value.
- For a readiness endpoint, call `client.Ready(ctx)` with a short deadline. It waits for a healthy connection and for registration of the handles cached when it is called. It does not check the namespace or any data.

## Not supported in this SDK

- Configuration binding, environment variables and a `Cratis` → `Chronicle` section: read your own variables and pass `WithConnectionString`.
- Named connection fallback: read the variable your orchestrator injects and pass it with `WithConnectionString`.
- Derived event store name: pass the store name from configuration.
- HTTP header, subdomain and authenticated-claim strategies, with their header-name and claim-type options: resolve the namespace in middleware (see Namespace resolution).
- Ambiguous header rejection: reject multi-valued tenant headers in your middleware.
- Development-fallback warning: run the start-up check and always pass `WithConnectionString` outside local work.
- Event store start-up log and header trust warning: log the binding yourself.
- Health check: expose `client.Ready(ctx)` through your own endpoint.

## Gotchas

- Omitting `WithConnectionString` silently connects to `localhost:35000` with the development credentials. An empty value is different: it fails client construction.
- `WithDevelopmentDefaults()` has no effect when `WithTLS` supplies a policy. An explicit `skipTlsValidation` in the URI also wins. Never use it in production; trust a private authority with `caCertificatePath` or `WithTLS` instead.
- `disableTls=true` without credentials in the URI sends no authentication, because the token endpoint requires TLS.
- The first `client.EventStore` call for a misspelt store or tenant creates it, and the handle looks healthy.
- `Dial` proves a reachable, compatible kernel. It says nothing about the store or the namespace.

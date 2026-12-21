# Go composition and transport options

## Routing and HTTP

Start from `r := metadata.DefaultOptions()` (package `github.com/cratis/arc.go/metadata`), then for example `r.RoutePrefix = "service"; r.SegmentsToSkip = 1; r.EnableQueryHTTPMethod = false` and pass `arc.Options{Routes:&r}`. Nil selects defaults: `api`, zero segments skipped, command and query names included, GET plus QUERY. A nonnil zero struct disables those defaults. Set `IncludeCommandName` or `IncludeQueryName` false only to omit a singleton's name; multiple operations of the same kind in the resulting namespace retain names. Explicit paths bypass the prefix. Build rejects collisions.

Use `arc.HTTPOptions{MaxBodyBytes: 256<<10, CorrelationHeader:"X-Request-ID"}` in `Options.HTTP` to change ingress budgets or correlation. Defaults:

| Fields | Meaning and default |
|---|---|
| `MaxBodyBytes`, `MaxQueryBytes`, `MaxResponseBytes` | Body 1 MiB, raw query 8 KiB, encoded publication 16 MiB (not a codec allocation limit). |
| `CorrelationHeader`, `QueryReaders` | X-Correlation-ID; standard GET and QUERY readers. Register a reader to replace one exact method once. |
| `ReadHeaderTimeout`, `ReadTimeout`, `WriteTimeout`, `IdleTimeout` | Owned server: 5s, 30s, 30s, 60s. Embedded servers configure these themselves. |
| `MaxHeaderBytes`, `ShutdownTimeout` | Owned server: 1 MiB headers, 30s shutdown. |

## Trust, discovery and execution

- `Environment` defaults to `Production`. `ExposeExceptionDetails` is false even in Development. Supply `Logger: slog.Default()` for diagnostics (nil is silent); `Clock` defaults to `time.Now` for receipts.
- Set `Authentication: []authentication.Handler{authentication.HostPrincipal()}` only when trusted outer code verifies credentials and uses `identity.WithPrincipal` on the request context. Without handlers the host does not authenticate. For JWTs the separate recipes module offers `jwtauth.Bearer(key, options...)`; constrain algorithms, issuer and audience to the deployment.
- Only behind a credential-verifying ingress that strips caller headers, replaces them and blocks direct access: construct `authentication.MicrosoftIdentityPlatform(authentication.MicrosoftIdentityOptions{TrustForwardedIdentityHeaders:true})`, check the error and register the handler. Zero trust ignores headers; `MaxPrincipalBytes` defaults to 64 KiB decoded; optional `Logger` warns on ignored headers. This is unsigned, not JWT verification.
- `Tenancy` normally selects `x-cratis-tenant-id`; choose it or a custom `TenantResolver`, not both. Configure `RequireTenant:true` and a verified `Membership` check when needed. Selection alone is not membership. See `cratis-arc-isolate-tenant`.
- Use `b.Policies().Register("dispatch", policy, authorization.PolicyOptions{})` for shared authorization; `Authorization.Fallback` applies to undeclared operations. Register validators through `b.Validators()`. `b.Use(auditMiddleware)` wraps HTTP before authentication, first registered outermost. Do not treat pre-authentication metadata as a verified caller.
- `arc.RegisterIdentityDetails(b,"badge",provider)` supplies a typed `identity.DetailsProvider[T]`; use `arc.RegisterScopedIdentityDetails(b,"badge",factory,keys...)` for request-scoped dependencies. Return `identity.Details[T]{IsUserAuthorized:true,Value:badge}` only after checking application entry. The default admits authenticated callers with empty details; one provider is selected automatically; with several set `Identity: arc.IdentityOptions{DetailsProvider:"badge"}`. Details do not grant operation permissions; `identity.DetailsWithRolesProviderFunc[T]` returning `identity.DetailsWithRoles[T]{Details:d,Roles:r}` adds display-only roles to the identity view.
- `Introspection: arc.IntrospectionOptions{Roles:[]string{"operator"}}` requires authentication and any matching exact role. Default Development is public; otherwise discovery requires authentication or is unmapped without handlers. Pointer `RequireAuthentication` explicitly overrides; true without handlers or false with roles is invalid. Pointer `Enabled` false disables command/query catalogs only, not schemas/rosters or the always-protected `/.cratis/me`.
- `b.AddUsersProvider("demo", usersFactory)` and `b.AddTenantsProvider("demo", tenantsFactory)` register lazy scoped roster sources. Results concatenate in order without deduplication; no providers yields an empty list. Use for display only.
- Set `ScopeFactory: factory` for scoped DI **or** `OpenResources: open` for operation-owned resources; `DependencyCatalog` checks declared keys, not runtime resolution. `CleanupTimeout` and `CommandOperations: commands.OperationOptions{CompensationTimeout: 10*time.Second}` bound distinct cooperative cleanup and recovery phases (both default 30s).

## Observables and diagnostics

For example `Observable: arc.ObservableOptions{AllowedOrigins: []string{"https://dispatch.example"}, MaxConnectionsPerOwner: 3}` allows an additional exact browser origin and lowers one owner's connection quota. Transport limits use zero for defaults:

| Fields | Budget and default |
|---|---|
| `MaxObservations`, `MaximumWait`, `CloseGrace`, `WriteTimeout` | 1024 owners including opening and unjoined; first result 5min; initial stream cleanup 5s; each streaming write/flush 10s. Join outstanding cleanup at Shutdown. |
| `MaxConnections`, `MaxConnectionsPerOwner`, `MaxSubscriptions` | 256 physical hub connections/app, 8 per subject/tenant owner, 64 outstanding operations/connection. Anonymous limits also consider peer IP. |
| `MaxOpenings`, `MaxOpeningsPerConnection`, `MaxQueryIDs` | 32 concurrent hub openings/app, 4 per connection, 1024 retained IDs/connection (no eviction). |
| `MaxOutboundJobs`, `MaxQueuedBytes`, `MaxStreamingBytes` | 64 pending/in-flight frames per connection, 32 MiB per connection, 256 MiB per app. Not bounds on application callbacks. |
| `KeepAliveInterval`, `ConnectionLifetime` | 30s heartbeat and 12h lifetime; lifetime also bounds anonymous ownership cookie. |
| `AllowedOrigins`, `AnonymousOwner` | Same-origin by default; no wildcard. Optional concurrent callback supplies verified anonymous session ownership instead of the per-anonymous-SSE-connection HttpOnly cookie; never authenticates. |
| `SingleRequestSubscribe` | `false`. When on, hub SSE subscribes in its own GET (`subscribe=`), so several replicas need no instance affinity. Same-origin or `AllowedOrigins` only. |

`Diagnostics` is nil by default. Create a bounded recorder with `observability.NewRecorder(observability.Options{EventCapacity:128})`, check the error and supply it to the builder options. `ArtifactLimit` defaults to 1000, `EventCapacity` to 256. For operator aggregate health, set `QueryHealth: &arc.QueryHealthOptions{Roles:[]string{"operator"}}` with authentication configured; nil leaves the query absent in every environment. The health observation pipeline has its own observation ceiling. Counts of hub operations and observations overlap; do not sum them.

# Resolve and verify tenant scope in Go

Use `github.com/cratis/arc.go` (package `arc`) and its `authentication`, `identity` and `tenancy` packages. Configure the builder once. Arc authenticates the request, installs the principal, resolves the tenant, then installs the selection in the request context. Names below are illustrative.

## Admit command and query executions

```go
func dispatchBuilder(auth authentication.Handler) (*arc.Builder, error) {
    membership := tenancy.MembershipFunc(func(ctx context.Context, p identity.Principal, id tenancy.ID) (bool, error) {
        if !p.IsAuthenticated() || id.IsDefault() { return false, nil }
        for _, claim := range p.Claims() {
            if claim.Type == "dispatch_tenant" && claim.Value == id.String() { return true, nil }
        }
        return false, nil
    })
    return arc.NewBuilder(arc.Options{
        Authentication: []authentication.Handler{auth}, RequireTenant: true, Membership: membership,
    })
}
```

Supply a handler that verifies credentials before publishing grants. The zero tenancy configuration selects `x-cratis-tenant-id`. `RequireTenant` is off unless requested; like `tenancy.Require(id)`, it rejects NotSet (`tenancy.ErrNotSet`), **not** the named `Default`. Membership is independent and optional; configure it even for public operations that access tenant data. For an external policy, call the authoritative grant store from `Membership.Authorize(ctx, p, id) (bool, error)` and propagate lookup failures. Shared callbacks must support concurrent calls. Do not assume registering a raw HTTP handler gives it command/query admission checks.

## Choose one selector

Set `arc.Options.Tenancy` to one of these `tenancy.Options` values; handle the builder error at startup. To validate separately, `resolver, err := tenancy.NewResolver(opts)` copies the options and returns an immutable resolver. Install it via `arc.Options.TenantResolver` **instead of** nonzero `Tenancy`.

| Options literal | Selection contract |
|---|---|
| `tenancy.Options{Header: "X-Dispatch-Tenant"}` | Override the header name; matching is case-insensitive. Multiple values, even identical ones, yield `ErrAmbiguousSelection`. Require ingress to reject duplicates before merging headers. |
| `tenancy.Options{Strategy: tenancy.Query, QueryParameter: "depot"}` | Use the URL parameter (default `tenantId`). Repetition is ambiguous; malformed query encoding fails. |
| `tenancy.Options{Strategy: tenancy.Claim, ClaimType: "active_depot"}` | First matching claim on the authenticated principal (default `tenant_id`); anonymous or missing yields NotSet. Not a list of authorized tenants. |
| `tenancy.Options{Strategy: tenancy.Subdomain, BaseDomain: "dispatch.example", Header: "X-Dispatch-Tenant"}` | One DNS label before the base in `request.Host`, lowercased; strips a valid port. No forwarded host lookup. Other ASCII hosts, including nested subdomains, fall back to the configured header. Unicode host errors instead; use ASCII/punycode. |
| `tenancy.Options{Strategy: tenancy.Fixed, FixedID: depot}` | Use a parsed configuration ID; reject missing configuration rather than accidentally selecting the zero-field fallback `development`. For local development use just `Strategy: tenancy.Fixed`. |

`tenancy.DefaultOptions()` exposes the defaults. Unknown strategies, invalid HTTP token header names and query/claim names containing whitespace, control characters or invalid UTF-8 fail construction (`ErrInvalidOptions`), even for unused selector names. Subdomain additionally requires a normalized DNS base with at least two labels, not an IP address. Missing request values select NotSet; malformed IDs are errors, not defaults.

For trusted host-specific selection, `arc.Options{TenantResolver: tenancy.ResolverFunc(func(ctx context.Context, r *http.Request) (tenancy.ID, error) { return verifiedRouteTenant(ctx, r) })}` delegates to your routing policy. Borrow the request only during `Resolve`; return errors for ambiguous or malformed input rather than falling back. Never accept forwarded identity headers unless verified ingress strips and replaces them and direct backend access is blocked.

## Bind work to the admitted tenant

`tenancy.ParseID(text)` preserves case and interior spaces; surrounding whitespace, invalid UTF-8 and control characters fail with `ErrInvalidID`. Empty text and `[NotSet]` parse to zero. `id.IsSet()` distinguishes zero from `tenancy.Default()`; `id.IsDefault()` includes both. Text and JSON string encoding use `id.String()` (`[NotSet]` for zero); invalid decoding leaves the ID unchanged.

```go
id, present := tenancy.TenantFrom(ctx)
if !present || id.IsDefault() { return errors.New("named tenant required") }
db, err := mongodb.DatabaseName("dispatch", id)
if err != nil { return err }
tickets := client.Database(db).Collection("tickets") // use for this execution only
```

After admission use this same mapping on writes and reads. With `github.com/cratis/arc.go/integrations/mongodb`, `mongodb.NewCollection[Ticket](client, mongodb.CollectionOptions{Database: "dispatch", Name: "tickets", Ownership: mongodb.ApplicationOwned})` creates a shareable binding for renderers, not a handle pinned to a tenant. Check the error; `Ticket` must be a named struct with a scalar BSON `_id`. Renderers select the database per admitted execution: `dispatch+<id>` for named nondefault tenants, bare `dispatch` for NotSet **and** Default. Invalid database names fail rather than being sanitized; prohibit tenant IDs differing only by case on MongoDB. See `cratis-arc-connect-storage` for connection and mapping details.

For each background job verify the job principal's membership and reject default IDs first, then pass `jobCtx := tenancy.WithTenant(ctx, id)` to that job's resource acquisition and work. Release its resources before starting the next job from the parent context. This creates a derived context, not a DI scope or a grant. An explicit zero shadows an inherited ID: `TenantFrom` reports presence even then.

## Development directory

```go
type depotDirectory struct{ id tenancy.ID }
func (d depotDirectory) ProvideTenants(context.Context) ([]tenancy.Tenant, error) {
    return []tenancy.Tenant{{ID: d.id, Name: "Coastal depot"}}, nil
}
// During builder configuration, with an already parsed depot ID:
// err := b.AddTenantsProvider("depots", func(context.Context, *execution.Scope) (arc.TenantsProvider, error) {
//     return depotDirectory{id: depot}, nil
// })
```

Register before build and check the error. Development discovery (`/.cratis/tenants`) uses lazy scoped providers in registration order. Display names and directory inclusion are not grants.

## Not supported in this SDK

- No development strategy or configurable ordered source list. Use `Fixed` locally; if multiple contracts are necessary implement one `ResolverFunc` with explicit precedence and reject conflicts.
- No membership-claim option. Check trusted grants in `MembershipFunc` as above.
- No ingress-verification declaration or duplicate-header host requirement switch. Enforce the ingress contract at the proxy and test rejection end to end.
- No strict validator-membership toggle. Put access decisions in `Membership`, not suppressible validation logic.

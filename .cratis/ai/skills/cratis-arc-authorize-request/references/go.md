# Enforce admission at the server in Go

Use packages under `github.com/cratis/arc.go`. Names are illustrative. Have trusted host middleware verify the credential and attach the resulting `identity.Principal` to the request context with `identity.WithPrincipal`. Set `arc.Options.Authentication` to `[]authentication.Handler{authentication.HostPrincipal()}` to consume that identity; the handler does not authenticate headers. `Principal.IsAuthenticated()` tests for a nonempty authentication type, not proof of a valid token. `MicrosoftIdentityPlatform` does not validate JWTs; enable `TrustForwardedIdentityHeaders` only behind an authenticating ingress that replaces untrusted headers and cannot be bypassed. Identity details providers enrich identity, not access decisions.

To write an authentication handler, verify bearer tokens, read the caller or react to authentication and authorization errors, read [Go: establish who is calling](go-authentication.md).

## Declare access

For an existing command registration add `commands.WithAuthorization[ClaimShift](metadata.Authorization{})` to require sign-in. With generated registrations, put `//arc:authorize` on the command declaration and regenerate; a comment alone does not enforce access. Run the server pipeline with an anonymous, forbidden and permitted caller; check `IsAuthorized()` and that only permitted calls execute.

| Intent | Registration or generator input |
| --- | --- |
| Either of two roles, plus a policy | `//arc:authorize roles=Coordinator,Dispatcher policy=CanAssign` or `metadata.Authorization{Requirements: []metadata.AuthorizationRequirement{{Roles: []string{"Coordinator", "Dispatcher"}, Policy: "CanAssign"}}}` passed to the same option. Roles are exact and case-sensitive. |
| Require a second role group as well | Append another `AuthorizationRequirement{Roles: ...}` to `Requirements`: OR within a list, AND across entries. All roles are checked before policies run in declaration order. |
| Declare a role once | `var Dispatcher = authorization.NewRole("Dispatcher", authorization.Describe("Dispatches shifts"), authorization.Carries(Supervisor))`, require it with `Roles: authorization.Names(Dispatcher)`, and declare it with `arc.Options{Authorization: authorization.Options{Roles: []authorization.Role{Dispatcher}}}` so `GET /.cratis/authorization` lists it with what every operation requires. Use `authorization.RoleName("name")` for a role that is not yours. Declaring a role grants it to nobody. Add `authorization.SystemOwnerRole()` to mark a role for the organization that owns the solution; it is assignable only in the system owner tenant. |
| Protect a read model | Pass `queries.WithModelAuthorization(rule)` to `queries.RegisterReadModel`. All queries sharing the model must agree on its declaration, even if overridden. |
| Override one query | Pass `queries.WithAuthorization[ShiftArgs](rule)` to its registration, or put `//arc:authorize policy=CanAssign` on the query. This replaces rather than augments the model rule. |
| Public exception | `//arc:allow-anonymous` or `metadata.Authorization{AllowAnonymous: true}` suppresses fallback. Do not combine with requirements. Tenant membership and independent filters still apply. |
| Protect undeclared operations | Before `arc.NewBuilder(opts)`, set `opts.Authorization.Fallback = &metadata.Authorization{}`. Without fallback an undeclared command, or a query with neither method nor model declaration, is public. |

## Register a policy

Register before `b.Build()` on the application's builder; check every registration and build error. Build compiles the combined catalog, rejects unknown policies and freezes the policy registry. Shared policy values must be safe for concurrent calls.

```go
err := b.Policies().Register("CanAssign", authorization.PolicyFunc(
    func(ctx context.Context, a authorization.Context) (authorization.Decision, error) {
        shift, ok := a.Resource.(ClaimShift) // match the registered command type
        if !ok || a.Principal.ID() == "" { return authorization.Deny("not permitted"), nil }
        // Application lookup, scoped to the verified caller and tenant.
        allowed, err := roster.CanAssign(ctx, a.Tenant, shift.ShiftID, a.Principal.ID())
        if err != nil { return authorization.Decision{}, err }
        if !allowed { return authorization.Deny("not permitted"), nil }
        return authorization.Allow(), nil
    }), authorization.PolicyOptions{})
```

`Resource` is the borrowed command or query arguments; do not retain or mutate it. `Target.Kind` and `Target.Identity` distinguish operations; use `ReceivedAt` for arrival-time rules. Deny missing state, and propagate read errors without granting access. Checks may repeat; never write in a policy. For operation-scoped dependencies, use `authorization.RegisterPolicy(b.Policies(), "CanAssign", newRosterPolicy, authorization.PolicyOptions{}, rosterKey)` where the factory takes `(context.Context, *execution.Scope)` and returns `(P, error)` for a type implementing `Authorize(context.Context, authorization.Context) (authorization.Decision, error)`. Declare the factory's DI keys rather than capturing request services.

For a policy deciding public access to a posted shift, use `authorization.PolicyOptions{EvaluatesAnonymous: true}` and a policy-only requirement. Guests reach evaluation only if **every** requirement is policy-only and opts in; policies receive an empty principal. Never infer ownership from two empty IDs.

## Shared gates and observable delivery

Add a registry-wide gate before ordinary filters and validation; it supplements declarations. For example, to require staff on all commands:

```go
err := b.Commands().AddAuthorizationFilter("staff", func(context.Context, *execution.Scope) (commands.AuthorizationFilter, error) {
    return commands.AsAuthorizationFilter(commands.FilterFunc(func(_ context.Context, inv *commands.Invocation) (commands.Result[commands.NoResponse], error) {
        c := inv.CommandContext()
        if !c.Principal().IsAuthenticated() || !c.Principal().HasRole("Staff") {
            return commands.Unauthorized(c.CorrelationID(), "staff required"), nil
        }
        return commands.Success(c.CorrelationID()), nil
    })), nil
})
```

For a query gate use `b.Queries().AddAuthorizationFilter`, `queries.AsAuthorizationFilter` and `queries.FilterFunc` returning `(queries.Result[any], error)`; obtain the snapshot from `inv.QueryContext()` and return `queries.Unauthorized[any](c.CorrelationID(), "staff required")` on denial. Query results do not serialize denial reasons. Both registrations accept dependency keys after the factory.

Observable queries recheck membership (if configured) and the prepared declaration per candidate. For an additional delivery decision register a synchronous guard; it receives subscriber metadata, not the producer or candidate rows:

```go
err := b.Queries().AddEmissionGuard("delivery", func(context.Context, *execution.Scope) (queries.EmissionGuard, error) {
    return queries.EmissionGuardFunc(func(ctx context.Context, c queries.EmissionContext) (queries.EmissionVerdict, error) {
        allowed, err := access.CanDeliver(ctx, c.Name(), c.Arguments(), c.Tenant(), c.Principal())
        if err != nil || !allowed { return queries.DenyAndTerminate, err }
        return queries.Allow, nil
    }), nil
})
```

`Allow` continues to later guards; `Suppress` skips only this candidate without advancing delivered state; `DenyAndTerminate` ends the subscription unauthorized. Failures close delivery. Use `FirstDelivered()` to tell whether anything has been delivered yet, `QueryContext()` and `CorrelationID()` for request metadata. An admission filter can use `inv.SetSubscriptionScope(ctx, value)` for detached per-subscription data accessible via `SubscriptionScope()`; it is not a live service scope. Guard factories accept declared DI keys and do not run for unary results.

For trusted background execution use `ctx = identity.WithPrincipal(ctx, identity.System("Dispatcher"))` before invoking the pipeline. System is not a bypass. Never elevate an inbound request this way.

## Not supported in this SDK

- Per-operation authentication schemes: `AuthenticationSchemes` entries are rejected. Select and verify acceptable credentials at the host boundary.
- Built-in recorded-state policy or state-aware guard helpers: read authoritative tenant-keyed state in a policy or guard; deny missing or unreadable state. Recheck write invariants at commit.
- Authorization-driven row narrowing: constrain the underlying query by verified caller and tenant before counts and paging; an emission guard cannot filter individual rows.
- Declarative credential scope ceilings: validate exact credential scopes independently of product roles before dispatch.
- Approval handoff: route through an approval workflow before permitting execution; sign-in or a policy pass is not approval.
- Declarative reactor role grants: establish a least-privilege trusted principal at the automation boundary instead.
- Resource-free requirement marker for failed binding: enforce resource-independent access at the host; reject malformed input without executing.

---
name: cratis-arc-tenancy-typescript
description: Use when configuring how an Arc Node (TypeScript) server selects, validates and carries the request tenant - selection sources, membership claim, reserved tenant IDs, deployment settings, observable connections, direct and reactor execution, and tenant routing to MongoDB, Drizzle or Chronicle. Not for other Arc SDKs or the cross-SDK isolation checklist (use cratis-arc-isolate-tenant), rules about who may act within a tenant (cratis-arc-authorize-request), or connecting storage (cratis-arc-storage-typescript).
license: MIT
---

# Resolve and carry the tenant in an Arc Node server

The Node server resolves one tenant per execution and carries it unchanged through authorization, validation, handlers, services and storage. Three decisions stay separate: **selection** (which tenant does the request name?), **membership** (may this principal use it?) and **storage routing** (which database, connection or namespace?). None implies another: a database per tenant does not stop a caller from naming someone else's tenant.

This skill covers the Node server SDK only. Other Arc SDKs offer different tenancy options; for those, and for the cross-SDK isolation checklist, use `cratis-arc-isolate-tenant` instead.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

## When to use

- **Configure tenancy** whenever one deployment holds data for more than one customer, or storage must follow a tenant: the MongoDB and Drizzle integrations refuse to run without one.
- **Pin one tenant** for a single-tenant deployment instead of leaving tenancy unconfigured (see Single tenant below).
- **Use authorization instead** (`cratis-arc-authorize-request`) for rules inside a tenant such as roles, ownership or policies. Tenancy decides only which tenant.
- **Use storage setup instead** (`cratis-arc-storage-typescript`) to connect MongoDB or Drizzle; this skill covers only how the tenant routes them.

## Runtime behavior

1. **Authenticate.** A rejected credential, or a missing principal on an operation that requires one, answers 401 before any tenant work.
2. **Resolve.** The server selects a candidate, normalizes and validates it, then applies the required-tenant and membership checks, answering 400 or 403. Nothing downstream runs for a rejected request.
3. **Carry.** The tenant is frozen into the execution context. Each execution gets its own service scope bound to that tenant; storage integrations route from it and never check membership.
4. **Hold.** A decision lasts as long as its execution: one HTTP request; one direct server-sent-event subscription; every subscription on one WebSocket or multiplexed server-sent-event connection (reconnect to switch tenant). Commands returned by a Chronicle reactor, and reactors and reducers activated in scopes, take the event's namespace; a direct call uses the context its caller supplies.

## Default path

For a service where every operation belongs to a tenant:

1. Authenticate the caller with a verified authentication handler (for example JWT bearer) or a host-verified principal. Without either, a claim source selects nothing.
2. Select the tenant from a verified claim, require one, and check it against a separate verified membership claim that lists only named tenants, never the reserved `default`.
3. Read the tenant only from the execution context; never re-read the request's selection in handlers or storage.
4. Run the checks under Verify below over HTTP before relying on it.

When callers switch between their memberships per request, select by header instead and keep the required and membership checks. See Configure selection and membership in your language reference; option names and defaults are under Tenancy options there.

## Selection and enforcement catalog

- **No tenancy configuration:** the default tenant header is used exactly as sent, or the tenant is absent. No normalization, requirement or membership; acceptable only behind a trusted caller that sets the header.
- **Single source:** one built-in source; configured tenancy without a source choice selects by header.
- **Ordered sources:** several built-in sources tried in order, when more than one client contract must coexist. The first nonempty value wins with no implicit fallback; a malformed winner answers 400 without trying later sources. Exclusive with a single source; nonempty, without duplicates.
- **Header:** a renameable request header, for clients that switch tenant per request. A selection, not proof. A repeated header that reaches the server comma-joined fails ID validation (400), but a proxy that collapses duplicates hides them: reject duplicate tenant headers at trusted ingress, before any normalization, and strip client-supplied ones where ingress sets the header. Browsers cannot attach headers to a WebSocket or an `EventSource`, so browser subscriptions get no tenant from it.
- **Query parameter:** a renameable parameter, for clients that cannot send headers. A repeated parameter selects its first value. URLs end up in logs, history and referrers, so use opaque tenant IDs; never put identifying tenant IDs such as customer names in URLs or error messages.
- **Claim:** an own string claim of an authenticated principal (renameable), when the identity provider assigns the active tenant. Anonymous callers select nothing; a nonstring value answers 400.
- **Subdomain:** the single label directly below a configured lowercase base domain, taken only from the host authority the adapter verified, never from `Host` or forwarding headers. As the single source it falls back to the header; ordered sources use only the declared ones.
- **Verified host authority:** supplied by the host adapter's native-context callback, for HTTP and for WebSocket upgrades; without it subdomain selection yields nothing.
- **Fixed:** one configured, already-lowercase tenant for every request (`development` when unset). It ignores the caller, so it is never membership evidence.
- **Development:** identical to fixed; it does not check the environment, so it is no production guard.
- **Tenant ID rules:** built-in sources lowercase the value, do not trim it, and require one DNS label of 1–63 letters, digits or inner hyphens; anything else answers 400.
- **Required tenant:** absence answers 400. Set it when every operation is tenant-scoped, so a missing tenant fails at the edge instead of inside storage. It checks presence only: `default` and every other well-formed ID pass.
- **Reserved `default`:** MongoDB and Drizzle route it to the base or single database, and Chronicle treats it as its own namespace. On a host that serves only named tenants, keep it out of membership grants and custom resolver answers, or deny it explicitly in an authorization filter, so it never reaches storage.
- **Membership claim:** the selected tenant must appear in a comma-separated own string claim of an authenticated principal (entries trimmed, lowercased, matched whole), otherwise 403; a missing claim is 403 too. Not evaluated without a selection, so pair it with required.
- **Custom resolver:** application code receives the request and the verified principal, may be asynchronous, and its answer is final: no normalization, validation, required check or membership. Returning nothing means no tenant; throwing answers 500. Use it for directory lookups or rules the built-ins cannot express; return lowercase DNS-label IDs and deny nonmembers through authorization, never validators, because a trusted direct caller can lower validation severity.
- **Rejection on operation routes:** commands and queries, including a direct server-sent-event query, answer 400 with a validation failure in the result and 403 with an unauthorized result; other routes answer a small error object.
- **Rejection on observable connections:** a WebSocket upgrade, per query or multiplexed, is refused with 400 or 403 before it opens. A multiplexed server-sent-event stream is different: opening it with a rejected tenant answers 500 (logged), and each subscribe or unsubscribe request resolves the tenant again, answering 500 when rejected and 404 when it resolves to a different tenant or caller than the stream. Send the same selection on the stream and every control request; with browser clients that means a claim or subdomain, not a header.
- **Startup validation:** combining single and ordered sources, empty or duplicate sources, an invalid query-parameter, claim or membership-claim name, a fixed tenant that is not already a valid lowercase ID, or an invalid base domain stop the server from starting.
- **Deployment settings:** scalar options bind from the tenancy section of settings files and environment variables; code wins per option. Ordered sources and the custom resolver are code-only. See Deployment configuration in your language reference.
- **Identity route:** the current-identity route exists only when an identity-details provider is configured. It answers 401 without a principal, then resolves the tenant like an operation, so required and membership apply. Catalog and schema introspection routes skip tenancy.
- **Development tenant list:** in development mode, fixture tenants (ID and display name) feed a local picker. The route exists only when discovery is mapped: authentication is configured, or discovery may be anonymous (Development environment, or explicitly allowed). The output must stay within 100 entries, 256 characters per field and 32 KiB, otherwise the request fails. The list neither selects nor authorizes and passes through tenancy itself; leave required off in the local configuration that serves a picker.

## Execution and storage catalog

- **Execution context:** every handler, filter and provider receives the tenant (absent when none). Code without that parameter reads the ambient context, which is per execution and absent outside one.
- **Scoped services:** keep tenant-specific handles such as collections or connections in scoped services, and key any singleton cache by the resolved tenant; a singleton that captures a scoped handle keeps the first tenant.
- **Direct execution:** jobs and in-process callers pass a complete context including the tenant. The server neither resolves nor checks it, so authorize the job's tenant first.
- **Explicit service scope:** create a scope for a given tenant to resolve tenant-scoped services outside an operation, such as per-tenant index maintenance, and dispose it afterward. Work run in a borrowed scope keeps that scope's tenant (only correlation and cancellation vary); create a new scope to change tenant.
- **Reactor-returned commands:** run with the triggering event's namespace as tenant and its correlation, so a reaction to one tenant's event acts only in that tenant.
- **Scoped Chronicle delivery:** an opt-in that constructs reactors and reducers in their own service scope per delivery, so they can use tenant-scoped services. The scope's tenant is the observation's namespace, with no principal and the event's correlation. A caller-owned Chronicle client must be created with the activator and the reactor result handler for the same event store; see `cratis-arc-invoke-command` for setup.
- **MongoDB:** requires a tenant. `default` uses the configured database and any other tenant `<database>+<tenant>`, lowercased. A database-name resolver replaces the mapping; a server resolver picks a server per tenant.
- **Drizzle:** requires a tenant. A database factory receives the lowercased tenant once per execution scope; a single configured database serves only `default`.
- **Chronicle:** the tenant is the event store namespace as given, not lowercased; no tenant means Chronicle's `Default` namespace, a different namespace from `default`. A nested command must share its parent's tenant and correlation.
- **Chronicle with MongoDB:** the kernel stores the `Default` namespace's read models in a database named `<prefix><event store>` and other namespaces in `<prefix><event store>+<namespace>`, where the prefix is the kernel's database-name prefix (empty unless configured). Set the MongoDB database to `<prefix><event store>` and keep tenant IDs lowercase so both agree. A selected `default` does not agree (Chronicle's `default` namespace, MongoDB's base database), and the kernel rejects a namespace named `es` for read models. Collections agree by default when Arc owns the Chronicle client, the MongoDB integration is configured and the read model is known by its class; with a caller-owned client or a custom read-model naming policy, align collection names yourself.
- **Single tenant:** pin `default` with the fixed source. With Chronicle, use a custom resolver returning `Default` instead (the fixed source accepts only lowercase): Chronicle then uses its default namespace while MongoDB and Drizzle lowercase it to their default database.
- **Scenarios:** a spec sets the tenant through the scenario's context. That proves handler behavior for a tenant, not resolution, membership or storage routing.

## Verify

Through HTTP against real storage, on a command, a query and an observable subscription:

- no selection: 400 when required;
- a malformed ID or a repeated tenant header: 400, and ingress rejects duplicates before they reach the server;
- `default` on a named-tenant host: denied, nothing read or written in the base database;
- a principal without the membership claim, and a nonmember: 403, nothing read or written;
- one principal acting in two named tenants concurrently: each succeeds with data only in its own database or namespace, with a subscription open across both;
- a multiplexed server-sent-event subscribe request with another tenant than its stream: refused;
- a reactor-returned command and a direct call: each lands in the intended tenant.

When data lands in the wrong place, look for a singleton holding a scoped handle, or integrations seeing different tenant ID case. Specs and runtime tests prove handler behavior; only the HTTP checks prove resolution and routing.

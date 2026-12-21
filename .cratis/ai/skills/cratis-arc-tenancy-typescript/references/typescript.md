# Tenancy in an Arc Node server

## Contents

- Configure selection and membership
- Tenancy options
- Rejections
- Subdomain selection
- Custom resolution
- Deployment configuration
- Read the tenant
- Direct execution
- Storage routing
- Development tenant list
- Verify
- Not supported in this SDK

Names such as `north`, `south`, `fleet`, `Vehicle` and `memberships` are illustrative.

## Configure selection and membership

Tenancy runs after authentication and before authorization, validation and handlers, so it needs a verified principal:

```typescript
import { ArcApplication, TenantResolverType, jwtBearer } from '@cratis/arc.core';

const builder = ArcApplication.createBuilder({
    authentication: [jwtBearer({
        jwksUrl: new URL('https://login.example/.well-known/jwks.json'),
        issuer: 'https://login.example/',
        audience: 'fleet-api',
        algorithms: ['RS256']
    })],
    tenancy: {
        resolverType: TenantResolverType.Claim,
        membershipClaim: 'memberships',
        required: true
    }
});
await builder.discover(new URL('./Features/', import.meta.url));
const app = await builder.build();
await app.run();
```

`jwtBearer` verifies the token and exposes its payload as the principal's claims. A token carrying `tenant_id: 'north'` and `memberships: 'north,south'` executes in `north`. Without `tenant_id` the answer is 400; with `tenant_id: 'west'`, or without `memberships`, it is 403. When the host verifies identity itself, replace `authentication` with `nativePrincipal: true` (the two are exclusive) and return `principal` from the adapter's native callback (see Subdomain selection).

The membership claim lists named tenants only. `required` accepts `default` like any other ID, and storage routes `default` to the base database, so on a named-tenant host never grant `default`, or deny it in an authorization filter.

To let a caller switch between memberships, select by header instead: remove `resolverType` (header is the configured default) and keep `required` and `membershipClaim`. To prefer the claim and fall back to the header, replace `resolverType` with `sources: [TenantResolverType.Claim, TenantResolverType.Header]`.

Omitting `tenancy` entirely is not the same as header selection: the `x-cratis-tenant-id` value is then used unchanged, with no lowercasing, validation, requirement or membership check.

## Tenancy options

All are optional members of `tenancy`.

| Option | Meaning |
|---|---|
| `resolverType` | One `TenantResolverType`: `Header`, `Query`, `Claim`, `Fixed`, `Development`, `Subdomain`. `Subdomain` here also falls back to the header. |
| `sources` | Ordered `TenantResolverType[]`; first nonempty value wins, with no implicit fallback. Cannot be combined with `resolverType`; must be nonempty without duplicates. |
| `httpHeader` | Header name for the header source; default `x-cratis-tenant-id`. |
| `queryParameter` | Query-string parameter for the query source; default `tenantId`. |
| `claimType` | Claim for the claim source; default `tenant_id`. Read only as an own string property of an authenticated principal's `claims` object; a present nonstring value is 400. |
| `fixedTenantId` | Tenant for `Fixed` and `Development`; default `development`. Must already be a lowercase valid ID. Neither source inspects the environment or caller. |
| `baseDomain` | Required for `Subdomain`: lowercase domain of at least two DNS labels, at most 253 characters, not an IPv4 address. |
| `required` | An unresolved tenant is rejected with 400. |
| `membershipClaim` | A selected tenant must appear in this own string claim of an authenticated principal, or in any of its repeated values in `principal.claimValues`: comma-separated, entries trimmed and lowercased, whole-ID match. Otherwise 403. Not evaluated when no tenant is selected. |
| `resolve` | `(request, principal) => string \| undefined`, optionally async; `request` is the Fetch `Request`, `principal` the authenticated one or `undefined`. Replaces everything above; see Custom resolution. |

Built-in sources lowercase the selected value and require a DNS label: 1–63 ASCII letters, digits or internal hyphens. Values are not trimmed. An invalid selected value is 400; later sources are not tried. Arc reads one header value: duplicates the adapter delivers comma-joined fail with 400, but a proxy that keeps only one copy hides them, so reject duplicate tenant headers at trusted ingress before any normalization. A repeated query parameter selects its first value. Use opaque tenant IDs where they appear in URLs, logs or error messages. `queryParameter`, `claimType` and `membershipClaim` must start with a letter and contain at most 64 letters, digits, `_` or `-`. Invalid options stop the server at startup.

## Rejections

| Cause | Status | Body on a command or query route |
|---|---|---|
| Missing required tenant, malformed ID, nonstring selection claim | 400 | Command or query result carrying a validation failure |
| Selected tenant not in the membership claim | 403 | Command or query result with `isAuthorized: false` |

Other Arc routes answer `{ error: 'Invalid tenant request' }` or `{ error: 'Forbidden' }`. No handler, filter or store runs for a rejected request. A 401 for a rejected or missing credential is answered before tenancy runs, and an exception thrown by `resolve` is logged and answered with 500.

Observable queries differ by transport:

| Transport | Rejected tenant |
|---|---|
| Direct SSE (`GET` on the query route with `Accept: text/event-stream`) | 400 or 403 with the query result, like any query |
| WebSocket upgrade, per query or on `/.cratis/queries/ws` | Upgrade refused with 400 or 403 before it opens |
| Multiplexed SSE stream `GET /.cratis/queries/sse` | 500 (logged), no stream |
| Multiplexed SSE `POST /.cratis/queries/sse/subscribe` or `/unsubscribe` | 500 when the tenant is rejected (404 for a query that declares caller identity); 404 when it resolves to a different tenant or caller than the stream |

Each multiplexed control request resolves the tenant again and must match the stream, so send the same selection on the stream and on every control request. A browser `EventSource` sends no custom headers, so with header selection the stream carries no tenant: select by claim or subdomain for browser clients.

`GET /.cratis/me` is mapped only when `identityDetails` is configured. It answers 401 without a principal, then resolves the tenant like an operation, so `required` and `membershipClaim` apply to a frontend's identity call. Introspection routes skip tenancy.

## Subdomain selection

`north.fleet.example` selects `north` with `baseDomain: 'fleet.example'`. Exactly one extra label matches. Arc reads the host only from the `authority` of the native request context that the host adapter supplies, never from `Host` or forwarding headers:

```typescript
import { cratisArc } from '@cratis/arc.express';

app.use(cratisArc(arc, request => ({ authority: verifiedHostnameFor(request) })));
```

`verifiedHostnameFor` is application code returning a host name established by trusted ingress configuration. The callback may be async and may also return `principal` (used only with `nativePrincipal: true`), `secure` and `remoteAddress`. Without an authority, or with a nonmatching host, the subdomain source selects nothing, so every entry point that admits requests must supply it:

| Host | Where the callback goes |
|---|---|
| Express | Second argument of `cratisArc(arc, native)` for HTTP; pass a second callback to the returned middleware's `injectWebSocket(httpServer, upgradeNative)` for observable WebSocket upgrades, which receives the raw `IncomingMessage` |
| Fastify | The `native` option of `app.register(cratisArc, { arc, native })`; it covers HTTP and WebSocket upgrades |
| Hono | Second argument of `cratisArc(arc, native)`, or the `native` option of `serveCratisArc(app, arc, { port, native })`; it receives the Hono context and covers WebSocket upgrades |
| Standalone Node | The `native` option of `app.run({ native })`; synchronous, receives the `IncomingMessage`, no `secure` |
| Fetch | The native context object as the second argument of `app.fetch(request, native)` or `app.handle(request, native)` |

## Custom resolution

Use `resolve` when the rule is more than a claim lookup, for example a membership directory:

```typescript
tenancy: {
    resolve: async (request, principal) => {
        if (!principal?.isAuthenticated) return undefined;
        const requested = request.headers.get('x-cratis-tenant-id')?.toLowerCase();
        return requested && await memberships.allows(principal.id, requested) ? requested : undefined;
    }
}
```

`memberships` is an application service. The returned string or `undefined` is final: Arc applies no sources, lowercasing, ID validation, `required` or `membershipClaim`. Return lowercase DNS-label IDs so every storage integration agrees, and never return an unchecked caller value. Do not throw to reject: a thrown error is answered with 500. To reject with 403 instead of continuing without a tenant, deny in command and query authorization filters (see `cratis-arc-authorize-request`); do not enforce membership in validators, because a direct caller can lower the blocking severity.

## Deployment configuration

`createBuilder` reads `appsettings.json`, then `appsettings.<Environment>.json` (environment from `DOTNET_ENVIRONMENT`, `ASPNETCORE_ENVIRONMENT`, then `NODE_ENV`), then double-underscore environment variables; tenancy options given in code win per property. Keys and `ResolverType` values are case-insensitive.

```json
{ "Cratis": { "Arc": { "Tenancy": { "ResolverType": "Claim", "MembershipClaim": "memberships", "Required": true } } } }
```

Bindable: `httpHeader`, `resolverType`, `baseDomain`, `queryParameter`, `claimType`, `fixedTenantId` (also accepted as `DevelopmentTenantId`), `required`, `membershipClaim`. Environment form: `Cratis__Arc__Tenancy__Required=true`. `sources` and `resolve` are code-only.

## Read the tenant

Every handler, filter and provider receives the execution context; `context.tenantId` is `string | undefined`. Code without that parameter reads the ambient one:

```typescript
import { currentContext } from '@cratis/arc.core';

const tenant = currentContext()?.tenantId; // undefined outside an Arc execution
```

Lifetime: an HTTP command or query resolves once per request; a direct SSE observable query keeps its request's tenant for the whole subscription; a WebSocket or multiplexed SSE hub connection resolves once when it opens and every subscription on it shares that tenant, so a client reconnects to switch (multiplexed SSE control requests must resolve to the same tenant, see Rejections). A browser cannot set headers on a WebSocket, so with header selection a browser's WebSocket subscriptions carry no tenant: select by claim, subdomain or query parameter there. Register tenant-specific handles as scoped services and include the tenant in any cache key held by a singleton; the build fails when an operation reaches a singleton that declares a scoped dependency, but it cannot see a cache you build yourself.

## Direct execution

Outside a request nothing resolves or checks a tenant; the caller supplies the whole context.

```typescript
import { randomUUID } from 'node:crypto';
import { Severity } from '@cratis/arc.core';

const context = {
    correlationId: randomUUID(),
    principal: { id: 'nightly-import', roles: ['system'], isAuthenticated: true },
    tenantId: 'north',
    signal: AbortSignal.timeout(5_000),
    allowedSeverity: Severity.Warning
};
const result = await app.server.executeCommand('Fleet.Vehicles.RegisterVehicle', { plate: 'AB 12345' }, context);
```

`execute(commandInstance, context)` does the same for a decorated command instance, `validateCommand(name, input, context)` and `validate(commandInstance, context)` stop before the handler, and `performQuery(name, input, context)` runs a query. Authorize the job for the tenant before building the context. Expect `result.isSuccess`; an `Unknown command` error means the fully qualified name is wrong.

To use tenant-scoped services outside an operation, for example per-tenant index maintenance at startup, create a scope for that tenant and dispose it:

```typescript
import { mongoCollection } from '@cratis/arc.mongodb';

const scope = app.server.services.createScope({ ...context, tenantId: 'south' });
try {
    const vehicles = await scope.resolve(mongoCollection(Vehicle));
    await vehicles.native.createIndex({ [vehicles.codec.fieldName('plate')]: 1 }, { unique: true });
} finally {
    await scope.dispose();
}
```

The collection belongs to `fleet+south`. `app.server.runInScope(scope, callback)` runs work in a scope you already own with that scope's tenant; only correlation and cancellation can vary, so create a new scope to change tenant.

## Storage routing

Each integration reads the tenant from the execution scope; none checks membership.

| Integration | Tenant `north` | Tenant `default` | No tenant |
|---|---|---|---|
| MongoDB, `database: 'fleet'` | database `fleet+north` | database `fleet` | fails |
| Drizzle | `databaseFactory('north', context)` | the factory, or the single `database` | fails |
| Chronicle | namespace `north` | namespace `default` | Chronicle's default namespace |

- **MongoDB:** `databaseNameResolver: (tenant, context) => 'fleet_' + tenant` replaces the naming; `serverResolver: (tenant, context) => uri` picks a server per tenant and is set instead of `client` or `server` (exactly one of the three). Both receive the lowercased tenant.
- **Drizzle:** `databaseFactory: (tenant, context) => pools.get(tenant)` may be async and receives the lowercased tenant once per execution scope. The application owns caching, credentials and disposal; reject unknown tenants in the factory rather than creating a pool per requested ID. Set exactly one of `database` and `databaseFactory`; `database` serves only tenant `default`.
- **Chronicle:** the tenant is passed as given, without lowercasing. Commands returned by a reactor run with the namespace of the triggering event as their tenant and the event's correlation. A nested command must share its parent's tenant and correlation, or it fails.
- **Scoped Chronicle delivery:** `withChronicle({ ..., activateArtifactsInScopes: true })` resolves reactors and reducers from a service scope per delivered batch, with the observation's namespace as tenant, no principal and the event's correlation, so they can use tenant-scoped services. A caller-owned client must be constructed with `chronicleArtifactActivator(() => app.server, eventStore)` as `artifactActivator` and `reactorCommandResultHandler(() => app.server, eventStore)` as `reactorResultHandler`; `cratis-arc-invoke-command` covers that setup and its ordering.
- **Chronicle read models read through MongoDB:** the kernel stores namespace `Default` in a database named `<prefix><event store>` and namespace `north` in `<prefix><event store>+north`, where the prefix is the kernel's configured database-name prefix (empty by default). Set `withMongoDB({ database })` to `<prefix><event store>` so both match. A selected `default` tenant does not match: Chronicle treats it as its own namespace while MongoDB maps it to the base database. The kernel rejects a namespace named `es` for read models. Collection names match by default when Arc owns the Chronicle client, `withMongoDB` is configured and the read model is known by its class; with a caller-owned client or a `readModelNamingPolicy`, align them yourself.
- **Single-tenant host:** `tenancy: { resolverType: TenantResolverType.Fixed, fixedTenantId: 'default' }` sends every request to the base MongoDB database or the single Drizzle `database`. With Chronicle, use `tenancy: { resolve: () => 'Default' }` instead, so events use Chronicle's default namespace and storage still lowercases to the base database; the fixed source rejects an uppercase ID at startup.

Registration and model access are covered by `cratis-arc-storage-typescript`.

## Development tenant list

For a local tenant picker, serve fixtures at `GET /.cratis/tenants`:

```typescript
ArcApplication.createBuilder({
    development: true,
    developmentTenants: () => [{ id: 'north', name: 'North depot' }]
});
```

A provider receives the execution context and may be async; an array of providers is aggregated in order. Without `development: true` the server refuses to start with providers; without providers the route returns `[]`. The output must stay within 100 entries of `{ id, name }`, 256 characters per field and 32 KiB serialized, otherwise the request fails. The route is a discovery route: it is mapped only when authentication is configured (handlers or `nativePrincipal`) or discovery may be anonymous (environment `Development`, or `introspection.requireAuthentication: false`). Where authentication is required, the default outside Development, only authenticated callers reach it. The list neither selects nor authorizes a tenant, and the route passes through tenancy like any other: leave `required` off in the local configuration that serves a picker.

## Verify

Through HTTP against real storage, on a command, a query and an observable subscription: no selection (400), a malformed ID (400), `default` on a named-tenant host (denied, nothing in the base database), a principal without the membership claim and a nonmember (403, nothing read or written), and one principal in two named tenants concurrently (each succeeds with data only in its own database or namespace) with a subscription open across them. Check that a multiplexed SSE subscribe request with another tenant than its stream gets 404, and that a reactor-returned command and a direct `executeCommand` land in the intended tenant. A scenario with `withContext({ tenantId: 'north', principal })` proves handler behavior for a given tenant only; it bypasses selection, membership and storage configuration.

## Not supported in this SDK

- No tenant override for a borrowed service scope: create a new scope or execution context for the other tenant.
- No built-in membership evaluator beyond the membership claim: use `resolve` or authorization filters.
- No mapping of tenant IDs between integrations: return one lowercase form everywhere.

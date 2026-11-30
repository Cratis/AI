---
name: cratis-arc-tenancy-typescript
description: Use when tuning tenant selection or storage routing for an Arc Node.js server, including claim-based or custom resolution and long-lived execution. Not for the basic tenant membership check (use cratis-arc-isolate-tenant).
license: MIT
---

# Tenancy in an Arc Node.js server

Arc for TypeScript resolves one tenant per execution, after authentication and
before your code runs, and carries it as `context.tenantId` through commands,
queries, services and storage integrations. Three decisions stay separate:

| Decision | Made by |
| --- | --- |
| Selection: which tenant does the request name? | Arc, from a header, claim, query string, subdomain, fixed value or your resolver |
| Membership: may this caller use it? | `tenancy.membershipClaim`, your `tenancy.resolve`, or authorization rules |
| Storage isolation: where do reads and writes go? | The storage integration (MongoDB, Drizzle, Chronicle) |

None replaces another. A database per tenant does not stop a caller from naming
someone else's tenant in a header. The package is `@cratis/arc.core`
(`ArcApplication`, `TenantResolverType`).

## Resolve a verified tenant

When the identity provider assigns one active tenant and callers cannot switch
it, select a tenant claim from verified authentication. If callers switch
tenants, keep Arc’s default header selector and use the membership check in
the `cratis-arc-isolate-tenant` skill (installed with `cratis/arc/server-typescript`).
In either tenant-only host, require a selection and verify membership. In this excerpt, `verifiedHandlers` holds the app’s authentication handlers:

```typescript
import { ArcApplication, TenantResolverType } from '@cratis/arc.core';

const builder = ArcApplication.createBuilder({
    authentication: verifiedHandlers,
    tenancy: { resolverType: TenantResolverType.Claim, membershipClaim: 'tenants', required: true }
});
```

With `tenant_id: 'acme'` and `tenants: 'acme, other'`, the execution receives
`acme`. No tenant is 400; a selected tenant absent from `tenants` is 403. The
built-in resolver normalizes case and rejects malformed IDs. Without tenancy
options, Arc only reads the header; that is not membership enforcement.

Read [tenant selection](references/tenant-selection.md) when selecting a tenant
through deployment configuration, ordered built-in sources, or a custom resolver.

## Storage follows the tenant

| Integration | Tenant `acme` | Tenant `default` | No tenant |
| --- | --- | --- | --- |
| MongoDB, `database: 'tasks'` | database `tasks+acme` (or `databaseNameResolver`) | `tasks` | request fails |
| Drizzle | the connection `databaseFactory('acme', context)` returns | `databaseFactory('default', context)` or, when configured instead, `database` | request fails |
| Chronicle | namespace `acme` | namespace `default` | namespace `Default` |

MongoDB and Drizzle lowercase the tenant; Chronicle passes it unchanged, so
return lowercase IDs from a custom resolver to keep all three aligned. A command
returned by a Chronicle reactor runs in the namespace of the triggering event.
None of these checks membership.

## Read the tenant, and keep it per request

Callbacks receive the execution context (`tenantId`, `principal`,
`correlationId`, `signal`, `allowedSeverity`); deep code can call
`currentContext()?.tenantId` (`undefined` outside an Arc execution).

| Execution | Tenant resolved | Holds |
| --- | --- | --- |
| HTTP command or query | once per request, after authentication | request scope |
| Observable query over SSE | once for the request | whole subscription |
| WebSocket or multiplexed hub | once when the connection opens | every subscription on it |
| Reactor-returned command | namespace of the triggering event | that command |
| Direct call (job) | `tenantId` in the context you pass | that call |

Keep tenant-scoped handles (collections, connections, caches) in scoped
services: a singleton can retain another request’s tenant. Background calls must supply
a tenant explicitly. Include it in cache keys; never log membership claims or
credentials.

## Specify and verify

`CommandScenario.for(...).withContext({ tenantId: 'acme', principal })` proves
your code uses the tenant it is given; it does not prove the resolver or storage
configuration. Cover a missing tenant, `default`, two named tenants,
a denied selection (403, nothing read or written), concurrent requests for two
tenants, long-lived work (observable queries, reactors) and direct calls.
`cratis-arc-testing-typescript` has the scenario setup; use `ArcScenario` with
HTTP requests to test the resolver itself.

## Route near misses

- Node host setup: `cratis-arc-select-backend-sdk`.
- Chronicle namespaces in .NET: the `cratis-chronicle-connect-application` skill (in `cratis/chronicle/client-dotnet`).
- Request authorization: `cratis-arc-authorize-request`.

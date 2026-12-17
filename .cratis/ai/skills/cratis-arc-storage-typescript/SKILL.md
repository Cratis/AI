---
name: cratis-arc-storage-typescript
description: Use when an Arc Node server needs tenant-scoped MongoDB or Drizzle access to read, page or observe existing read models. Not for defining the query endpoint (use cratis-arc-expose-query).
license: MIT
---

# Read and observe stored models

Storage adapters bind a declared model to an existing collection or table. They resolve the store from the execution context, not from a query parameter. Resolving a handle in a singleton defeats this isolation. For tenant resolution itself use `cratis-arc-tenancy-typescript`.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

## Default path

1. Use the adapter for the store that owns the data. Declare the model fields and key to match the stored representation. For SQL, register the table mapping and deploy the schema separately; registration does not migrate it.
2. Register the adapter and models at startup. Resolve the model reader inside the current tenant scope; supply a tenant even in background work.
3. Build the filter on the server from typed input and the verified principal. Pass Arc paging and sorting to the reader: the database counts the matching records before slicing, and the key breaks sort ties. Do not accept arbitrary database filters or slice a materialized list.
4. Test against the actual store with matching data in two tenants. Check isolation, the total before paging, and stable page boundaries. A query-shape test (`cratis-arc-testing-typescript`) does not prove isolation. Add observation only if callers need replacement snapshots after writes.

## MongoDB capabilities

- `withMongoDB`, `readModels` — register each model to enable scoped collection injection and keyed lookup for commands.
- `client` — reuse an application-supplied driver client; choose exactly one client, server URI or server resolver.
- `server` — let the adapter manage clients for a fixed URI. Server and database may come from Cratis MongoDB configuration.
- `serverResolver` — select a URI from tenant and context when tenants use different servers.
- `database` — use the base name for the default tenant and the base plus `+` and tenant ID for others. A database name or a database name resolver is required.
- `databaseNameResolver` — override database selection from tenant and context for existing naming schemes.
- `mongoClientFactory` — resolve a client for the current context when native client access is needed.
- `mongoCollection` — inject a registered model’s scoped collection; `native` exposes driver operations including writes.
- Field and key metadata — map declared fields; an explicit key maps to `_id`, otherwise use the conventional identity field. A model with no declared fields, no identity, or multiple keys is rejected at registration of its collection. No global BSON conventions or class maps are installed.
- `namingPolicy` — preserve property names and pluralize collection names by default; choose camel case or supply property and collection naming rules to match existing data.
- `collectionName` — override just the collection name; `resolveMongoCollectionName` applies the same resolution outside registration.
- `ignoreConventions` — opt out of conventional document conversion only for a deliberately driver-shaped model.
- `codec` — serialize, deserialize, translate a field name or encode an identity for native operations. GUIDs use standard UUID binary, concepts their underlying value, dates BSON dates, date-only noon UTC, time-only the Unix epoch date, durations strings; nested models embed and derived types carry `_derivedTypeId`.
- GeoJSON — encode or decode points, line strings and polygons with longitude first; the application owns spatial indexes and filters.
- `find` — materialize matching models, optionally with driver find options; it is not bounded by the page cap, so limit it yourself.
- `findById` — read one converted key or return null if absent.
- `queryPage` — count, sort and page in MongoDB; sort requests use declared fields and an unknown field is answered as a bad request before the store is queried. Supply driver find options for additional server-side constraints.
- `maxPageSize` — bound a page (default 100, configurable from 1 to 10000); an oversized page or unpaged result is answered as a bad request and requires explicit paging.
- `maxObservableItems` — bound a full observation snapshot (default 1000, configurable from 1 to 10000); narrow the filter rather than emitting a truncated result.
- `observe` — stream replacement lists for a filter. Change streams require a replica set or sharded cluster, including for the initial read.
- `observeById` — stream one model, including null on deletion.
- `observeIterable`, `observeByIdIterable` — consume list or keyed snapshots by asynchronous iteration instead of subscription.
- `current` — obtain the observation snapshot without maintaining a subscription; release observation resources when finished.
- `mongoDBWatcher`, `changes` — consume scoped collection change events rather than rereading snapshots. A non-resumable stream error terminates every subscriber rather than silently skipping an interval; resubscribe and re-read state. This is not durable delivery.
- Watcher `observe`, `join`, `select` — filter each collection, join a second and optionally third, then project their replacement lists whenever any changes. Direct selection accepts collections, filters and a selector. All collections must belong to the watcher’s scope.
- `MongoReadModels` — choose the raw reader instead of model conversion for driver-shaped documents: supply a client, collection name, tenant database resolver and input/context filter factory.
- Raw `find`, `findById` — retain the application filter even for an identity lookup; accept only a primitive identity or BSON object ID.
- Raw `queryPage`, `page` — use Arc query options or an explicit page request with driver options; set a page cap (any positive integer, default 100) and allowlist sortable fields for Arc sorting.
- Raw `readModel`, `subjectFor` — mark complete documents for typed release; projections are not supported here. The subject is the document's string `__subject` field, otherwise its string or finite-number `_id`; supply a subject extractor only with a model.

## SQL capabilities

- `withDrizzle`, `dialect` — register the adapter for PostgreSQL, MySQL or SQLite when the model lives in a table.
- `database` — supply a database for default-tenant access only; configure exactly one database or factory.
- `databaseFactory` — resolve a database synchronously or asynchronously per tenant and context; the application owns database lifetime.
- `tombstonesDatabase` — return the Chronicle event store database of a namespace (or undefined) so rows a rehearsal or branch removed stay hidden; without it they remain visible there.
- `readModels` — register model/table pairs once. Match each declared field to a table property (not necessarily its physical column name). The table must have a primary key; it is the sort tiebreaker.
- `drizzleReadModel` — inject the scoped reader. Command read-model lookup requires one primary key mapped to a declared field.
- `drizzleDatabase`, `native` — obtain the scoped native database for writes or custom statements.
- `find` — read filtered rows up to `maxPageSize` with optional model sorting; a larger result fails and requires `queryPage`.
- `findOne` — read the first match, or no value.
- `findById` — resolve a single mapped primary key from a string, or return null for a missing row.
- `queryPage`, `maxPageSize` — push count, sort, limit and offset into SQL; cap page size (default 100, configurable from 1 to 10000).
- Column codecs — convert driver values in both directions: dialect-specific GUIDs, string/number/GUID concepts, date-only, time-only, duration, or validated JSON. MySQL string concepts can specify a varchar length (1–65535).
- Column builders — apply a codec through the PostgreSQL, MySQL or SQLite column builder matching the table dialect.
- `observation` — omit for ordinary reads; enable in-process notifications for local announced writes, or PostgreSQL notifications for changes from other writers.
- `notifyChanged` — announce changed tables or registered models to local observers after writes. In-process mode only: with PostgreSQL notifications it publishes nothing and the database trigger is the only source.
- `observe`, `observePage`, `observeById` — subscribe to replacement lists, counted pages or a single row. A list is bounded by `maxPageSize` and a larger result fails; use a page for large lists.
- `current`, `close` — fetch a lazy observation’s current value or release its sessions.
- `listener` — supply a dedicated PostgreSQL listener for the same tenant database as the reader; it is a factory called with tenant and context, and the context provides cancellation. The node-postgres adapter accepts a fresh, unconnected, dedicated client or a factory for one.
- `postgresqlChangeTrigger`, `schema` — generate trigger SQL for a migration on each observed base table; specify its actual schema if not declared on the table. The adapter does not install triggers, and notifications do not replay missed writes.

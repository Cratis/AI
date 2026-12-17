# Store access in a Node server

## Contents

- Packages and stores
- Register MongoDB and query a collection
- Placement and tenants
- Model mapping and names
- Read and page
- Observe
- Watch and join collections
- Raw documents
- Command lookup
- Failures
- Verify
- Not supported in this SDK

Names in the examples are illustrative.

## Packages and stores

| Store | Package | Peers the application installs |
| --- | --- | --- |
| MongoDB | `@cratis/arc.mongodb` | `mongodb`, `rxjs` |
| SQL tables through Drizzle | `@cratis/arc.drizzle` | `drizzle-orm`, `rxjs` |

Both also need `@cratis/arc.core` and `@cratis/fundamentals`. Importing a package adds its registration method (`withMongoDB`, `withDrizzle`) to the Arc application builder; `withMongoDB(builder, options)` and `withDrizzle(builder, options)` are the function forms. This file covers MongoDB. For SQL read [SQL with Drizzle](typescript-drizzle.md).

## Register MongoDB and query a collection

```typescript
import { field } from '@cratis/fundamentals';
import { key, query, queryOptions, readModel, service, type QueryOptions } from '@cratis/arc.core';
import { mongoCollection, type MongoCollection } from '@cratis/arc.mongodb';

export class Shipment {
    @field(String) @key() id!: string;
    @field(String) depot!: string;
}
const shipments = mongoCollection(Shipment);

@readModel()
export class DepotShipments {
    @query(service(shipments), queryOptions())
    static page(items: MongoCollection<Shipment>, options: QueryOptions) {
        return items.queryPage({}, options);
    }
}
builder.add(DepotShipments).withMongoDB({ server: mongoUri, database: 'dispatch', readModels: [Shipment] });
```

`mongoCollection(Type)` is the service token for a model listed in `readModels`; `service(token)` injects the collection for the current scope. Build the filter (`{}` above) on the server; `cratis-arc-expose-query` covers the query declaration itself.

## Placement and tenants

`MongoDBOptions`:

| Option | Meaning |
| --- | --- |
| `readModels` | Required. Model classes that get an injectable collection and command lookup. |
| `client` | An application-owned `MongoClient`; the application closes it. |
| `server` | One URI. Arc creates, caches and closes the client. |
| `serverResolver(tenantId, context)` | A URI per tenant; clients are cached by URI. |
| `database` | Base database name. |
| `databaseNameResolver(tenantId, context)` | Full database name per tenant; replaces the `database` rule. |
| `eventStoreDatabaseNameResolver(namespace)` | Event store database of a Chronicle namespace, which holds what a rehearsal removed; default `<database>+es+<namespace>`. Reads in a rehearsal need this or `database`. |
| `namingPolicy`, `collectionName(model)`, `ignoreConventions` | See Model mapping and names. |
| `maxPageSize`, `maxObservableItems` | Integers from 1 to 10000; see Read and page, Observe. |

- Supply exactly one of `client`, `server` and `serverResolver`, and at least one of `database` and `databaseNameResolver`.
- `server` and `database` may come from configuration instead: keys `Cratis:MongoDB:Server` and `Cratis:MongoDB:Database`. Values in code win, and any of the three client options in code replaces the configured server.
- The tenant comes from the execution context and reaches the resolvers lower-cased. Tenant `default` reads `database`; any other tenant reads `<database>+<tenant>`.
- Every access needs a tenant. Resolve collections in the request or command scope, never in a singleton. In background work create a scope that carries the tenant.
- `mongoClientFactory` is a service token; `(await scope.resolve(mongoClientFactory)).get(context)` returns the driver client for that context when native client access is needed.

## Model mapping and names

- Declare every stored field with `@field(Type)` from `@cratis/fundamentals`. Mark the identity with `@key()` from `@cratis/arc.core`, or name the field `id` or `_id`. The key is always stored as `_id`. A model without field metadata, without a key, or with several `@key()` fields is rejected.
- `collection.codec` is the `MongoDocumentCodec` for the model: `serialize(value)`, `deserialize(document)`, `fieldName(name)` (stored name for a declared field) and `id(value)` (stored identity). Use `fieldName` and `id` to build filters and native writes in stored names.

| Declared type | Stored as |
| --- | --- |
| `Guid` | Standard UUID binary |
| A concept (`ConceptAs` with `static valueType`) | Its underlying value |
| `Date` | BSON date |
| `DateOnly` | Date at 12:00 UTC |
| `TimeOnly` | Date on 1970-01-01 UTC |
| `TimeSpan` | String |
| `Point`, `LineString`, `Polygon` from `@cratis/fundamentals/geospatial` | GeoJSON, longitude first |
| A nested class with `@field` members | Embedded document |
| A class with `@derivedType(id)` from `@cratis/fundamentals` | Its fields plus `_derivedTypeId` |

- `encodeGeometry(shape)` and `decodeGeometry(Point, document)` convert geometry outside a model. Creating `2dsphere` indexes and writing spatial filters is application work.
- No global BSON conventions or class maps are installed, so other code using the same driver is unaffected.
- `defaultMongoNamingPolicy` keeps property names and pluralizes the class name: `Shipment` → `Shipments`, `Category` → `Categories`, `Box` → `Boxes`. Irregular plurals are not known (`Person` → `Persons`); set the name yourself when the writer differs.
- `camelCaseMongoNamingPolicy` camel-cases both properties and the collection name. A custom policy is `{ propertyName(name), collectionName(type) }`.
- `collectionName: type => ...` overrides only the collection name. `resolveMongoCollectionName({ namingPolicy, collectionName }, Type)` gives the same answer outside registration.
- Reading documents written by a .NET service with its default naming: spell the fields as stored (`Title`, not `title`), or select the camel-case policy when that service uses camel case. A wrong name fails silently: fields read as missing.
- `ignoreConventions: true` copies documents to and from the class without key mapping or value conversion. Use it only for a model that is already driver-shaped.

## Read and page

`MongoCollection<T>`:

| Member | Result |
| --- | --- |
| `find(filter?, options?)` | `T[]`. Not bounded by `maxPageSize`; pass a `limit` in the driver options. |
| `findById(id)` | `T` or `null`. Accepts a primitive, `Guid`, concept, `ObjectId` or UUID binary. |
| `queryPage(filter, options, findOptions?)` | An Arc query page: counts, sorts, skips and limits in MongoDB. |
| `native` | The driver collection, for writes, aggregation and indexes. |
| `codec` | The document codec. |

- Filters are driver filters in stored names. Build them from typed input and the verified principal, never from request JSON.
- `queryPage` takes the `QueryOptions` injected with `queryOptions()`. Pages start at zero. `findOptions` are driver find options without `skip` and `limit`; its `sort` is `{ field: 1 | -1 }` and applies after the client's sort field.
- `_id` is always the final sort key, so page boundaries are stable.
- A client sort field resolves to a declared field and then to its stored name. An unknown field, including `$where`, answers 400 before MongoDB is queried.
- `maxPageSize` defaults to 100. A requested page size above it answers 400, and so does an unpaged request whose result is larger.
- Typed reads retry recognized transient failures twice. Writes through `native` are not retried: `await items.native.insertOne(items.codec.serialize(shipment))`.

## Observe

```typescript
@query({ observable: true }, service(shipments))
static all(items: MongoCollection<Shipment>) {
    return items.observe();
}
```

| Member | Emits |
| --- | --- |
| `observe(filter?)` | The full matching list, again after every change to the collection. |
| `observeById(id)` | The document, or `null` while it does not exist. |
| `observeIterable(filter?)`, `observeByIdIterable(id)` | A promise of the same values as an async iterable, without RxJS. |
| `readForObservation(filter?)` | One bounded snapshot read, as used by observation. |

- `observe` and `observeById` return a `MongoObservable`: an RxJS `Observable` with `current()`, which resolves `{ hasValue: true, value }` without subscribing. After `current()`, either subscribe or dispose it with `await using` or `[Symbol.asyncDispose]()`.
- The iterable forms have `current()` and `close()`, close when the loop exits, and can be iterated once.
- `maxObservableItems` defaults to 1000. A larger snapshot fails; narrow the filter.
- Change streams need a replica set or sharded cluster. A standalone server fails with `MongoDB observe requires a replica set with change streams`, including for the first read.
- The stream opens before the first snapshot, so a change between the two is not lost. Disposing the scope closes every open observation.

## Watch and join collections

`mongoDBWatcher` is a scoped service token. It shares one change stream for the tenant database within the scope.

```typescript
@query({ observable: true }, service(mongoDBWatcher), service(shipments), service(scans))
static board(watcher: MongoDBWatcher, items: MongoCollection<Shipment>, seen: MongoCollection<Scan>) {
    return watcher.observe(items, { depot: 'north' }).join(seen)
        .select((shipmentList, scanList) => ({ shipmentList, scanList }));
}
```

| Member | Result |
| --- | --- |
| `changes(collection)` | An `Observable` of the driver's change events for that collection. |
| `observe(collection, filter?)` | A builder; call `join(collection, filter?)` once or twice, then `select(selector)`. |
| `select(collections, filters, selector)` | The same thing without the builder, for any number of collections. |

- `select` emits a first combined snapshot, then recomputes it after a change to any participating collection. Each list is bounded by `maxObservableItems`.
- Every collection must come from the same scope as the watcher, or the call fails with `MongoDB watcher requires a collection from the same tenant and scope`. `collection.belongsTo(databaseName, context)` is the check it uses.
- The driver resumes errors it recognizes as resumable. Any other error terminates all subscribers with an error; the watcher never silently reconnects and skips an interval. Resubscribe in a fresh scope and re-read state. This is not durable delivery.

## Raw documents

Use `MongoReadModels` when a query needs whole driver documents instead of decoded classes. It is constructed by the application, not injected.

```typescript
const rows = new MongoReadModels<{ _id: string; depot: string }, string>({
    client,
    databaseForTenant: tenant => directory.database(tenant),
    filterFor: (depot, context) => admittedDepotFilter(context, depot),
    sortableFields: ['depot']
}, 'Shipments');
return rows.queryPage(context, depot, options);
```

| Option | Meaning |
| --- | --- |
| `client` | Required driver client. |
| `databaseForTenant(tenantId, context)` | Required. The tenant is passed as it is on the context. |
| `filterFor(input, context)` | Required. The server-side filter applied to every operation. |
| `maxPageSize` | Positive integer, default 100. |
| `sortableFields` | Stored field names a client may sort by. Sorting by any other field fails. |
| `readModel` | Marks each document as that model for typed release. |
| `subjectFor(document)` | Subject for a marked document; only valid together with `readModel`. |

| Member | Result |
| --- | --- |
| `find(context, input, options?)` | All documents matching the filter. |
| `findById(context, input, id)` | The filter intersected with `_id`; `id` is a string, finite number, boolean, bigint or `ObjectId`. |
| `queryPage(context, input, options, findOptions?)` | An Arc query page from `QueryOptions`. |
| `page(context, input, { page, pageSize }, options?)` | `{ items, paging }` with `paging.totalItems` and `paging.totalPages`. |

- Both paging forms count in MongoDB, add `_id` as the last sort key and reject a page size above `maxPageSize`. `queryPage` also rejects an oversized unpaged result.
- With `readModel` set, keep whole documents: a driver `projection` is rejected. The subject is a non-empty string `__subject` field, otherwise a string or finite-number `_id`, otherwise `subjectFor`. A document with none of these fails.
- For plain application documents omit `readModel` and `subjectFor`.

## Command lookup

`withMongoDB` and `withDrizzle` each register a resolver, `MongoReadModelForCommandResolver` and `DrizzleReadModelForCommandResolver`. A command that declares `@inject(commandReadModel(Shipment))` receives the model whose identity equals the command key, read in the current scope. Each resolver exposes `supports(type)` and `find(type, key)`. Do not register a second integration as owner of the same model.

## Failures

| Message | Cause |
| --- | --- |
| `MongoDB requires exactly one of client, server, or serverResolver` | None or several were supplied, counting configuration. |
| `MongoDB requires database or databaseNameResolver` | Neither is set in code or configuration. |
| `A tenant is required for MongoDB access` | The scope has no tenant. Pass one explicitly in direct and background calls. |
| `MongoDB database resolver returned no database`, `MongoDB server resolver returned no server` | A resolver returned an empty value; reject unknown tenants there instead. |
| `MongoDB model <Name> requires @field metadata` | The model declares no fields and conventions are on. |
| `MongoDB model <Name> requires @key() or an id field` | No identity field. |
| `MongoDB model <Name> declares multiple keys` | More than one `@key()`. |
| `MongoDB Guid requires standard UUID binary` | The stored value uses a legacy UUID representation; migrate the documents. |
| `Unknown MongoDB derived type: <id>` | `_derivedTypeId` has no registered class. |
| `maxPageSize must be between 1 and 10000`, `maxObservableItems must be between 1 and 10000` | Out-of-range bound. |
| `MongoDB observation exceeds maxObservableItems` | The observed filter matches too many documents. |

## Verify

Run the query against a real store with matching data in two tenants. Check that each tenant sees only its own rows, that the total is counted before paging, and that page boundaries are stable under a repeated sort value. `cratis-arc-testing-typescript` checks the query's shape only; it does not prove isolation.

## Not supported in this SDK

- Transactions across stores and a durable change-stream checkpoint: re-read state after a reconnect.
- Global BSON class maps or convention packs: map per model with `@field`, or use `native` for exceptions.
- Paged observation on a MongoDB collection method: return `observe(filter)` from an observable query and let Arc page each emitted list, within `maxObservableItems`.

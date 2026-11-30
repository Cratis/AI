---
name: cratis-arc-storage-typescript
description: Use when an Arc Node.js server must read or observe read models in MongoDB or a SQL database through Drizzle. Not for defining a query (use cratis-arc-expose-query).
license: MIT
---

# MongoDB and SQL storage for an Arc Node.js server

Two optional packages connect read models to a database. Importing the package
adds its method to the builder. Both pick the database from the resolved tenant
(see `cratis-arc-tenancy-typescript`), never from a query argument, and both
need the model's `@field` declarations.

| Package | Builder method | Peer | Use for |
| --- | --- | --- | --- |
| `@cratis/arc.mongodb` | `withMongoDB` | `mongodb@^6.21.0` | documents, change-stream observation |
| `@cratis/arc.drizzle` | `withDrizzle` | `drizzle-orm` `^0.45.0`, `rxjs` | PostgreSQL, MySQL, SQLite tables |

For query methods and argument binding, use `cratis-arc-expose-query`.

## Query the existing store

Use MongoDB for a document read model. Choose [SQL with Drizzle](references/drizzle.md) when the model lives in a SQL table.

This excerpt assumes an Arc application `builder`, a MongoDB `client`, and
a tenancy setup that supplies a tenant. Use `default` for the base database.

```typescript
import { field, Guid } from '@cratis/fundamentals';
import { query, queryOptions, readModel, service, type QueryOptions } from '@cratis/arc.core';
import { mongoCollection, type MongoCollection } from '@cratis/arc.mongodb';

export class TaskRecord {
    @field(Guid) id!: Guid;
    @field(String) title!: string;
}
const tasks = mongoCollection(TaskRecord);

@readModel()
export class TaskQueries {
    @query(service(tasks), queryOptions())
    static page(items: MongoCollection<TaskRecord>, options: QueryOptions) {
        return items.queryPage({}, options);
    }
}
builder.add(TaskQueries).withMongoDB({ client, database: 'tasks', readModels: [TaskRecord] });
```

- `@key()` marks the field stored as `_id`; without it a field named `id` is
  used (or `_id`). Multiple explicit keys are rejected. With conventions
  enabled a key is required and only `@field` properties are mapped.
  Use `ignoreConventions` only when deliberately opting out of BSON mapping.
- List every injected model in `readModels`. `mongoCollection(Type)` resolves to
  the collection in the current tenant's database.
- Options: `client` or `server` (URI), `database` (default; other tenants use
  `<database>+<tenantId>`), `databaseNameResolver(tenant, context)`,
  `serverResolver`, `namingPolicy`, `collectionName(model)`,
  `ignoreConventions`, `maxObservableItems` (1000), `maxPageSize` (100, at most
  10 000). `withMongoDB` also reads `Cratis:MongoDB:{Server,Database}`.
- Build owner filters from the verified principal
  (`items.find({ owner: principal.id })`), never from a caller-supplied filter.
- **Naming.** `defaultMongoNamingPolicy` keeps declared property names and
  pluralizes the class name (`TaskRecords`); `camelCaseMongoNamingPolicy`
  camel-cases both. To read documents a .NET service wrote with the default
  policy, spell fields as .NET does (`Title`).
- **Storage format.** `Guid` is standard UUID binary (subtype 4); a concept is
  its underlying value; `Date` a BSON date; `DateOnly` a date at 12:00 UTC;
  `TimeOnly` a date on 1970-01-01 UTC; `TimeSpan` a string; nested decorated
  models embed; `@derivedType('id')` adds `_derivedTypeId`. No global BSON
  conventions or class maps are installed.
- **Geospatial.** Declare `@field(Point)` (also `LineString`, `Polygon`) from
  `@cratis/fundamentals/geospatial`; longitude comes first. Stored as GeoJSON;
  creating `2dsphere` indexes and `$near` filters is the application's job.
- **Paging.** `queryPage(filter, options)` pushes count, sort, skip and limit
  into MongoDB. Only declared fields may sort (an unknown field, including
  `$where`, answers 400); an `_id` tiebreaker keeps order stable.
- **Observing.** `observe(filter?)` emits full lists, `observeById(id)` one
  document or `null`, `observeIterable(filter?)` an async iterable without RxJS.
  All use change streams, which need a replica set or sharded cluster; a
  standalone server fails before the initial read.
- **Watcher and joins.** Resolve `mongoDBWatcher` in the same scope as the
  collections: `watcher.changes(books)` streams change events;
  `watcher.observe(books, filter).join(authors, filter).select((a, b) => ...)`
  recomputes a combined result when either changes. Join only collections from
  the same scope. A non-resumable error terminates subscribers; resubscribe,
  because the watcher never silently skips an interval. It is not a durable
  event consumer.

## Pitfalls

- A singleton holding a collection or connection keeps the first tenant; keep
  handles in scoped services or resolve through the tokens.
- Do not slice arrays in memory to page a database result; use `queryPage`.
- A read model class used for storage needs `@field` metadata; a missing one
  fails with `MongoDB model <Type> requires @field metadata`.

## Verify

Run a query against the real store with records in two tenants. Verify the
result contains only the selected tenant’s rows and reports the total before
paging. For an observation, write a matching row and check the replacement
snapshot; MongoDB needs a replica set or sharded cluster. Use
`cratis-arc-testing-typescript` for query shape, not as proof of isolation.

# SQL with Drizzle

## Contents

- Register and page a table
- Options and tenants
- Tables, models and codecs
- Read and page
- Write and announce changes
- Observe
- PostgreSQL notifications
- Failures

Names in the examples are illustrative. The package is `@cratis/arc.drizzle`; the application installs `drizzle-orm`, `rxjs` and its own database driver.

## Register and page a table

This excerpt assumes an Arc application `builder` and an initialized Drizzle SQLite `database` for the default tenant.

```typescript
import { field, Guid } from '@cratis/fundamentals';
import { query, queryOptions, readModel, service, type QueryOptions } from '@cratis/arc.core';
import { sqliteTable, text } from 'drizzle-orm/sqlite-core';
import { DrizzleDialect, drizzleReadModel, guidCodec, sqliteColumn, type DrizzleReadModels } from '@cratis/arc.drizzle';

export const tasks = sqliteTable('tasks', {
    id: sqliteColumn(guidCodec(DrizzleDialect.SQLite))('id').primaryKey(),
    title: text('title').notNull()
});
export class TaskRecord {
    @field(Guid) id!: Guid;
    @field(String) title!: string;
}
@readModel()
export class TaskQueries {
    @query(service(drizzleReadModel(TaskRecord)), queryOptions())
    static page(rows: DrizzleReadModels<TaskRecord>, options: QueryOptions) {
        return rows.queryPage(undefined, options);
    }
}
builder.add(TaskQueries).withDrizzle({ dialect: DrizzleDialect.SQLite, database,
    readModels: [{ type: TaskRecord, table: tasks }] });
```

## Options and tenants

| Option | Meaning |
| --- | --- |
| `dialect` | `DrizzleDialect.PostgreSQL`, `.MySQL` or `.SQLite`. |
| `database` | One Drizzle database, usable by tenant `default` only. |
| `databaseFactory(tenant, context)` | A database per tenant, returned directly or as a promise. The application caches and disposes. |
| `readModels` | `[{ type, table }]`, each model once. |
| `maxPageSize` | Integer from 1 to 10000, default 100. |
| `tombstonesDatabase(namespace, context)` | Returns the Chronicle event store database of a namespace, or undefined. Without it, rows a rehearsal or branch removed stay visible there. |
| `observation` | Omit for plain reads; see Observe. |

- Supply exactly one of `database` and `databaseFactory`.
- In a rehearsal or branch, only `DrizzleReadModels` queries read its rows. SQL on `native` reads the production tables, a MySQL table has no rehearsal or branch, and reading a `pgSchema` table fails once the rehearsal or branch has rows of its own.
- The tenant comes from the execution context and reaches the factory lower-cased. Every access needs one; resolve readers in the request or command scope, never in a singleton.
- Arc checks each table against its model at startup. It never creates, alters or migrates the database: add a column to the table, the model and an application-owned migration together.

## Tables, models and codecs

- Each `@field` needs a column under the **same property key** of the Drizzle table object; the SQL column name is yours.
- The table needs a primary key. Rows are selected with the declared fields plus the primary-key columns; only declared fields materialize on the model.
- Keyed lookup (`findById`, `observeById`, command lookup) needs exactly one primary-key column that is also a declared field.
- A column codec (`ColumnCodec`: `sqlType`, `toDriver(value)`, `fromDriver(value)`) converts an Arc type. Wrap it with the builder for the table's dialect: `pgColumn(codec)('name')`, `mysqlColumn(codec)('name')`, `sqliteColumn(codec)('name')`.

| Codec | Column type |
| --- | --- |
| `guidCodec(dialect)` | `uuid` (PostgreSQL), `char(36)` (MySQL), `text` (SQLite) |
| `conceptCodec(Concept, ConceptCodecKind.String, dialect)` | `text` |
| `conceptCodec(Concept, ConceptCodecKind.String, DrizzleDialect.MySQL, length)` | `varchar(length)`, length 1 to 65535; MySQL only |
| `conceptCodec(Concept, ConceptCodecKind.Number, dialect)` | `double precision`, `double`, `real` |
| `conceptCodec(Concept, ConceptCodecKind.Guid, dialect)` | As `guidCodec` |
| `dateOnlyCodec`, `timeOnlyCodec` | `date`, `time`; `text` on SQLite |
| `timeSpanCodec` | `text` |
| `jsonCodec(dialect, validate)` | `jsonb`, `json`, `text`; `validate` turns the parsed value into the typed one |

A concept class declares `static readonly valueType` (`String`, `Number` or `Guid`) because generics are erased; the kind passed to `conceptCodec` must match it.

## Read and page

`DrizzleReadModels<T>`, injected with `service(drizzleReadModel(Type))`. `DrizzleFilter` is a Drizzle `SQL` expression or `undefined` for no filter.

| Member | Result |
| --- | --- |
| `find(filter, sorting?)` | `T[]` up to `maxPageSize`. A larger result fails; use `queryPage`. |
| `findOne(filter)` | First match or `undefined`. |
| `findById(key)` | `T` or `null`. The string key is parsed to the key field's type (number, `Guid`, concept). |
| `queryPage(filter, options)` | An Arc query page: count, sort, limit and offset run in SQL. |
| `table` | The registered table. |

- Sorting accepts declared fields only; an unknown field answers 400. Primary-key columns are appended to every order, so page boundaries are stable.
- A requested page size above `maxPageSize` answers 400, and so does an unpaged `queryPage` whose result is larger.

## Write and announce changes

```typescript
@command()
export class RenameTask {
    @field(Guid) @key() id!: Guid;
    @field(String) title!: string;

    @inject(drizzleDatabase<TasksDatabase>())
    async handle(database: DrizzleHandle<TasksDatabase>) {
        await database.native.update(tasks).set({ title: this.title }).where(eq(tasks.id, this.id));
        database.notifyChanged(tasks);
    }
}
```

`command`, `inject` and `key` come from `@cratis/arc.core`; `TasksDatabase` is the application's Drizzle database type. `drizzleDatabase<TDatabase>()` is the token for the scoped `DrizzleHandle`. `native` is the tenant's Drizzle database, for writes and custom statements. `notifyChanged(...targets)` takes registered tables or model classes; an unregistered target fails. Inside a command the announcement is delivered once, after the command finishes.

## Observe

Observation is opt-in through `observation`:

| Value | Sees |
| --- | --- |
| `DrizzleObservation.InProcess` | Only writes announced with `notifyChanged` in this process. |
| `{ mode: DrizzleObservation.PostgreSQLNotify, listener }` | Committed changes from any process; PostgreSQL only. |

| Member | Emits |
| --- | --- |
| `observe(filter?)` | The full list, up to `maxPageSize`. A larger result fails; narrow the filter or use `observePage`. |
| `observePage(filter, options)` | A counted query page; unpaged options are bounded by `maxPageSize` as well. |
| `observeById(key)` | The row or `null`. |

Each returns a `DrizzleObservable`: an RxJS `Observable` that re-reads after each change to the table. `current()` resolves `{ hasValue: true, value }` without subscribing; `close()` ends its sessions. Return it from a query declared with `@query({ observable: true }, ...)`. Disposing the scope closes all of a reader's observations.

## PostgreSQL notifications

```typescript
import { Client } from 'pg';

observation: {
    mode: DrizzleObservation.PostgreSQLNotify,
    listener: (tenant, context) => nodePostgresListener(new Client(connectionFor(tenant)))
}
```

- `listener(tenant, context)` returns a `PostgreSQLListenerConnection`, directly or as a promise. `context.signal` aborts when the listener is no longer needed.
- `nodePostgresListener(client)` adapts a `pg` client, which the application installs. `nodePostgresListener(factory, config)` calls the factory instead. The client must be **new, unconnected and dedicated**: not from a pool and not shared with the reader.
- Route the listener and the reader to the same tenant database.
- Install the trigger in an application migration, once per observed base table. `postgresqlChangeTrigger(table)` returns the SQL for a table declared with `pgSchema`. For a plain `pgTable` pass the schema it lives in: `postgresqlChangeTrigger(table, { schema: 'public' })`. Aliased tables are rejected.
- Arc never installs the trigger at runtime, and notifications do not replay changes made during a disconnect.
- The database trigger is the only invalidation source in this mode. `notifyChanged` still validates its target but publishes nothing locally, so a write to a table without the trigger never reaches an observer.
- There is no fallback to in-process observation. A missing, disabled or incompatible trigger fails the observation; while the listener is disconnected Arc pauses reads, keeps each subscriber's last snapshot and reconnects.
- To use another driver implement `PostgreSQLListenerConnection`: `connect()`, `query(text, values?)` resolving `{ rows }`, `onNotification((channel, payload) => ...)`, `onDisconnect(error => ...)` and `close()`.

## Failures

| Message | Cause |
| --- | --- |
| `Drizzle requires exactly one of database or databaseFactory` | Both or neither supplied. |
| `A tenant is required for Drizzle access` | No tenant on the context. Pass it explicitly in direct and background calls. |
| `Drizzle database is only available for the default tenant` | A named tenant with only `database`. Use `databaseFactory`. |
| `Drizzle tenant database resolver returned no database` | The factory returned nothing. |
| `A Drizzle read model requires a primary key for stable paging` | The table has no primary key. |
| `Drizzle model <Name> requires @field metadata` | The model declares no fields. |
| `Drizzle model <Name> has no column for field: <field>` | No table property with that key. |
| `Duplicate Drizzle read model: <Name>` | A model registered twice. |
| `Drizzle command read models require a single primary key` | Keyed lookup on a composite key. |
| `Drizzle observation is not enabled; set observation: DrizzleObservation.InProcess in withDrizzle` | Observing without `observation`. |
| `PostgreSQL observation requires DrizzleDialect.PostgreSQL` | Notify mode on another dialect. |
| `PostgreSQL listener requires a dedicated, unconnected pg Client` | A pooled or invalid client was passed. |
| `PostgreSQL change trigger requires an explicit migration schema` | A plain `pgTable` without the `schema` option. |
| `varcharLength requires a MySQL string concept and a length between 1 and 65535` | A length on another dialect or kind. |

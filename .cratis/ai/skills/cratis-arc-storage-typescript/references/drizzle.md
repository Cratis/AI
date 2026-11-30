# Query and observe a SQL read model

## SQL with Drizzle

This excerpt assumes an Arc application `builder` and your initialized Drizzle SQLite `database` for the default tenant.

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

- Each `@field` needs a column under the **same property key** of the Drizzle
  table object (the SQL column name is yours); the table needs a primary key.
  Registration fails otherwise. The selection includes declared model fields
  and primary-key columns; only declared fields materialize on the model.
- Options: `dialect` (`DrizzleDialect.PostgreSQL | MySQL | SQLite`), `database`
  (default tenant only), `databaseFactory(tenant, context)` (sync or async; the
  application caches and disposes), `readModels`, `maxPageSize`, `observation`.
  Supply exactly one of `database` or `databaseFactory`. Access without a
  tenant, or to a named tenant with only `database`, fails.
- **Codecs** map Arc types to columns: `guidCodec(dialect)` (`uuid`, `char(36)`,
  `text`), `conceptCodec(Concept, ConceptCodecKind.String | Number, dialect)`,
  `dateOnlyCodec`, `timeOnlyCodec`, `timeSpanCodec`, `jsonCodec(dialect,
  validate)`, wrapped by `pgColumn`, `mysqlColumn` or `sqliteColumn`. A concept
  class declares `static readonly valueType` because generics are erased.
- **Schema.** Arc checks table against model at startup and never creates,
  alters or migrates the database. Add the column to the table, the model and a
  migration together (for example a drizzle-kit migration you own).
- **Writes** go through `drizzleDatabase<TDatabase>()` injected into `handle()`;
  `database.native` is the Drizzle database. `queryPage` pushes count, sort,
  limit and offset into SQL.
- **Observation is opt-in.** `DrizzleObservation.InProcess` sees only writes
  announced with `database.notifyChanged(table)` in this process.
  `{ mode: DrizzleObservation.PostgreSQLNotify, listener }` sees committed changes
  from any process. Install the trigger SQL in an application migration. For a
  plain `pgTable`, call `postgresqlChangeTrigger(table, { schema: 'public' })`
  if the table is in `public`; otherwise pass its actual schema. For a table
  declared with `pgSchema`, call `postgresqlChangeTrigger(table)`.
  Use `nodePostgresListener` (`pg` `^8`) with a **new, unconnected, dedicated**
  `pg.Client` per listener. Route the listener and reader to the same tenant
  database. Arc does not install the trigger at runtime, and NOTIFY does not
  replay changes that happened during a disconnect.

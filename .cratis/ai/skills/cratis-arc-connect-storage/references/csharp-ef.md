# Bind an EF Core context in C#

Reference `Cratis.Arc.EntityFrameworkCore`. Use `arc.WithEntityFrameworkCore(o => o.ConnectionString = connectionString)` during Arc host registration, or set `Cratis:EntityFrameworkCore:ConnectionString` and call `arc.WithEntityFrameworkCore()`. Arc infers SQLite (`Data Source=dispatch.db`), PostgreSQL (`Host=…;Database=…`) or SQL Server (`Server=…;Initial Catalog=…`). Unknown formats fail; selecting a provider does not migrate a schema.

## Map the existing table

```csharp
using Cratis.Arc.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class DispatchReader(DbContextOptions<DispatchReader> options) : ReadOnlyDbContext(options)
{
    public DbSet<Shipment> Shipments => Set<Shipment>();
}

public class ShipmentMap : IEntityTypeConfiguration<Shipment>
{
    public void Configure(EntityTypeBuilder<Shipment> table)
    {
        table.ToTable("outbound");
        table.Property(s => s.Depot).HasColumnName("hub");
    }
}
```

Put each entity's physical mapping (table, columns, keys, indexes, relationships) in an `IEntityTypeConfiguration<T>` class. Arc discovers these maps and, while building the model, applies the map for the entity type of every public `DbSet<T>` property on the context; you do not repeat it in `OnModelCreating`. This works only for contexts registered through Arc (discovery or the helpers below); a directly constructed context gets no maps. Rules:

- Write exactly one map class per entity type, implementing the interface for that type only; every context exposing the type (for example a reader and a writer) shares it. A second map for the same type makes model creation fail.
- An entity without a public `DbSet<T>` property on the context is not mapped automatically; expose the set.
- Arc creates the map through dependency injection, so it may take constructor dependencies. The model is built once per context type and reused for every tenant, so a map must never depend on tenant or request state.
- If you override `OnModelCreating`, call `base.OnModelCreating(model)` first: it applies the maps and then the concept conversions. Configuration you add after it overrides the map.

With a configured connection, `AutoDiscoverDbContexts` defaults on. Arc discovers public `BaseDbContext` subclasses except `[IgnoreAutoRegistration]`, registering `ReadOnlyDbContext` subclasses read-only. For restricted registration set `AutoDiscoverDbContexts = false`; use `configureEfCore: ef => ef.AddDbContext<DispatchWriter>()` for an explicitly writable context on the configured connection, `services.AddDbContextWithConnectionString<DispatchWriter>(connectionString)` for a writable context on its own connection string, or `services.AddReadOnlyDbContextWithConnectionString<DispatchReader>(connectionString)` for a query-only one. Both connection-string forms accept an optional `(serviceProvider, options)` callback and keep provider inference, concept support, observation and connection resolution. `DiscoverAndRegisterDbContexts()` requests discovery on the EF builder. Read-only registration adds no-tracking and a save interceptor; it is not a database permission boundary. Resolve inside the admitted scope: even a pooled context resolves connection purpose and tenant at open time.

`optionsBuilder.AddConceptAsSupport()` adds query expression/parameter handling for plain EF options. For structured JSON, mark the property `[Json]` (`Cratis.Arc.EntityFrameworkCore.Json`); register a custom `System.Text.Json` converter via `o.JsonConverters.Add(new RoutingDetailsConverter())` if the stored representation needs one. For command model lookup expose a public `DbSet<T>` on the read-only context and mark `T` with `[ReadModel]`.

## Query and observe

```csharp
var admitted = db.Shipments.Where(s => s.Depot == admittedDepot);
var one = await admitted.SingleOrDefaultAsync(s => s.Id == id);
var page = await admitted.OrderBy(s => s.Id).Skip(offset).Take(size).ToListAsync();
var live = db.Shipments.Observe(s => s.Depot == admittedDepot);
```

Validate the offset, bound size and restrict client sort fields. `Observe` applies query-context sorting, paging and counts; `ignoreQueryContext: true` is for auxiliary sets. For one row use `ObserveSingle(s => s.Depot == admittedDepot && s.Id == id)` or `ObserveById(id)` when the key alone suffices. Singles emit null on no match and remain subscribed. Dispose subscriptions when done.

`WithEntityFrameworkCore()` registers observation. With manual registration call `services.AddEntityFrameworkCoreObservation()` and use the Arc context helpers or `.AddObservation(serviceProvider)` on EF options. SQLite observes intercepted local saves only. For external PostgreSQL writes provision the LISTEN/NOTIFY function and trigger or permit setup. For SQL Server pre-provision Service Broker and grant query-notification permissions; automatic enablement may terminate existing connections. Test a real external write, not just listener startup.

## Write only to application-owned tables

Use a writable `BaseDbContext` with an application-assigned key:

```csharp
await writer.Shipments.Upsert(item);
await writer.SaveChangesAsync();
```

Choose `await writer.Shipments.UpsertAsync(item)` instead only when you understand the mapping: supported single-table scalar mappings execute native SQL immediately on SQLite, PostgreSQL and SQL Server, without flushing other changes or updating tracked instances. Reload stale tracked values. Other providers, unset generated values, SQL Server identity, navigation/owned, shadow/complex, inheritance or multi-table mappings can fall back to tracking and **require a save**. Use tracked `Upsert` explicitly for predictable deferred writes.

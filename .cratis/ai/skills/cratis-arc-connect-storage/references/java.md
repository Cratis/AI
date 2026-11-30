# Bind a Java read model with Spring Data

In the Arc Spring Boot host, add `io.cratis:arc-spring-data-mongodb` with Spring Data MongoDB, or `io.cratis:arc-spring-data-jpa` with Spring Data JPA and the database's JDBC driver. Configure the Spring connection to the writer's database using deployment secrets. The integration uses Spring-managed operations or entity-manager factories; do not construct a client per request. Names below are illustrative.

## MongoDB

Use Spring's object mapping for routine reads. Match the stored `_id` type as well as its value (for example, use `@MongoId(FieldType.STRING)` when the writer stores a BSON string). Bind physical names explicitly when needed:

```java
@io.cratis.arc.artifacts.ReadModel
@Document(collection = "dispatches")
record Dispatch(@MongoId(FieldType.STRING) String id, @Field("zone_code") String zone) {}
```

For one non-tenant database inject `MongoOperations`. With optional tenancy and a single operations bean, Boot's fixed resolver accepts only a null tenant. For tenant isolation set `cratis.arc.tenancy.required=true` and provide one `TenantAwareMongoOperationsResolver`; let Boot adapt the same resolver for observation and command lookup. Supply actual isolated operations, not just a tenant label on a global template:

```java
@Bean
TenantAwareMongoOperationsResolver dispatchStores(Map<String, MongoOperations> stores) {
    // Here each bean name is the authorized tenant ID and each template has its own database.
    return tenant -> new TenantMongoOperations(tenant, Objects.requireNonNull(stores.get(tenant)));
}
```

Inside the blocking scope established by `TenantContextBridge.withTenant`, inject `TenantContextMongoAccess` and use:

```java
var ops = access.operationsForCurrentTenant();
var item = ops.findById(id, Dispatch.class);
var selected = Query.query(Criteria.where("zone").is(zone));
var total = ops.count(selected, Dispatch.class);
var rows = ops.find(selected.with(MongoQueryRequestAdapter.toPageable(request)), Dispatch.class);
```

Missing context fails unless you explicitly configured a fallback tenant; never configure one to recover from rejected placement. `operations(admittedTenantId)` is the explicit `TenantId` overload. For a driver pipeline or index, `ops.getCollection("dispatches")` uses the physical name. `collectionForCurrentTenant(Dispatch.class)` and `collection(admittedTenantId, Dispatch.class)` instead use the Fundamentals `NamingPolicy` (default pluralizes read-model names) and driver codecs, **not** `@Document` and Spring converters. Customize the naming policy bean for this path. For scalar concepts on the mapped path register paired read/write converters, e.g. `MongoCustomConversions.create(a -> { a.registerConverter(new ZoneRead()); a.registerConverter(new ZoneWrite()); })`.

Apply authorized criteria to both count and fetch. Validate allowed sort fields and bound page size first: `toSort(request)` leaves a blank field unsorted; `toPageable(request)` treats size zero as unpaged and uses zero-based pages. For a Spring repository already scoped to this database, `MongoQueryPageAdapter.toQueryPage(repo.findAll(MongoQueryRequestAdapter.toPageable(request)))` preserves total elements. Only for application-owned documents use native mapped operations such as `ops.insert(item)`, `ops.save(item)`, `ops.updateFirst(selected, update, Dispatch.class)` and `ops.remove(selected, Dispatch.class)`. Command handlers get no storage transaction by default: `cratis.arc.spring-data.mongodb.command-transactions-enabled=true` or `cratis.arc.spring-data.jpa.command-transactions-enabled=true` opts in for the fixed store with its aligned transaction manager only.

For change-stream-capable MongoDB (replica set or sharded cluster), with `queries` being the injected Boot-registered `MongoObservableQuery` (`io.cratis.arc.springdata.mongodb`), `MongoObservations.observeList(queries, Dispatch.class, Criteria.where("zone").is(zone), admittedTenant)` returns a demand-aware Java `Flow.Publisher<List<Dispatch>>` of replacement snapshots. `observe` is equivalent; `observeSingle` emits the first match, nothing on an empty result. Use ID criteria for a single record. For an explicitly limited Spring `Query`, use `queries.observePublisher(Dispatch.class, query, admittedTenant)`. Cancel subscriptions when done. `MongoObservationOptions` controls initial/maximum reconnect delays (100 ms/30 s), cursor await time (500 ms) and buffer capacity (1); this does not bound the number of documents in a snapshot.

For command model injection, `MongoReadModelForCommandResolver` discovers concrete mapped `@ReadModel` documents and reads by a key of the mapped ID type in the command's tenant. Do not use a fixed-template `MongoCommandReadModelResolver` as a tenant router.

## JPA

Map the writer's physical schema and register the entity with the persistence unit. For example:

```java
@Entity @Table(name = "dispatches") @io.cratis.arc.artifacts.ReadModel
public class DispatchRow {
    @Id private String id;
    @Column(name = "zone_code") private String zone;
    protected DispatchRow() {}
}
```

Use JPA `@Convert(converter = ZoneConverter.class)` on a concept field with an `AttributeConverter<Zone,String>` that maps the scalar both ways. Use `@EmbeddedId` for a structured single identifier. For fixed storage use the host's entity manager or Spring Data repository: `em.find(DispatchRow.class, id)` or `JpaQueryPageAdapter.toQueryPage(repo.findAll(JpaQueryRequestAdapter.toPageable(request)))`. The JPA request adapter has the same `toSort`, zero-based page and size-zero semantics as Mongo. Apply row restrictions before paging; `findAll` is only for unrestricted reads.

For command state, `JpaReadModelForCommandResolver` takes its type claims from `JpaPersistenceUnitResolver.readModelTypes()` and calls `resolve(tenantId, tenantNamespace)`. The fixed unit only accepts no tenant and no namespace. For tenant databases register a resolver advertising the mapped `@ReadModel` entity classes, looking up the authorized pair and returning its certified unit, e.g. `JpaPersistenceUnit.builder(factory).tenant(tenantId, tenantNamespace).transactionManager(manager).build()`. The manager must belong to that exact factory. Unknown placement must not return a default unit. Entities need one identifier matching the command key. This resolver does not route arbitrary injected repositories.

Inject the Boot-registered `JpaObservableQuery` (`io.cratis.arc.springdata.jpa`) as `queries`. `JpaObservations.observePublisher(queries, DispatchRow.class)` selects all rows and emits replacement lists; `observeShared(scope, queries, DispatchRow.class)` shares the observation and replays the latest list. For a selective snapshot pass a `JpaSnapshotQuery` lambda to `queries.observePublisher(DispatchRow.class, em -> em.createQuery("select d from DispatchRow d where d.zone = :zone", DispatchRow.class).setParameter("zone", zone).getResultList(), admittedTenant)`. Use an observable query bound to the correct factory: the tenant argument filters notifications, not rows or connections. On the writer call `publisher.publish(DispatchRow.class, admittedTenant)` through `DatabaseChangePublisher`. The transaction-aware notifier coalesces duplicate notices until commit; without synchronization it emits immediately. `JpaObservationOptions` defaults to a 25 ms coalescing window and buffer capacity 64. External writes need an external notification bridge or fresh reads.

## Not supported in this SDK

- No Arc connection template/HTTP credential directory, identity cache/invalidation, schema-purpose switch or named Mongo sinks. Resolve authorized placement in host configuration/resolver beans; manage credentials and their rotation there.
- No Arc class-map packs, convention filters, direct-connection, pool, general resilience or command-body logging switches. Configure Spring converters and the managed driver; avoid logging documents or credentials.
- No automatic row-release/decryption hook, renderer quotas or joined observation builder. Use the owning service for protected data, constrain criteria/pages/subscriptions, and refresh a joined result on changes from every input.
- No Arc read-only JPA context, upsert helper or automatic cross-process JPA invalidation. Use restricted database permissions, application-owned transactional persistence and explicit notifications.
- No Arc Neo4j placement, scoped graph session or graph-view adapter. Query the owning graph service.

Verify routing with the same ID and different known values in two admitted tenants. For a missing result compare the resolved database, physical name, ID encoding and mapped fields before changing any data.

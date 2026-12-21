# Spring Data with Arc in Java

## Contents

- Setup
- Query a repository
- Paging and sorting
- Current state for a command
- Observe MongoDB
- Observe JPA
- Sharing and callbacks
- Observation options
- Route JPA by tenant
- Route MongoDB by tenant
- Tenant-bound MongoDB access
- Naming policy
- Store concepts
- Command transactions
- Replaceable beans
- Not supported in this SDK

All type, field and bean names in the examples (`ParcelView`, `ParcelViewRepository`, `tenantStores` …) are illustrative.

## Setup

Add the integration for the store the application already uses; one is enough.

```xml
<dependency>
  <groupId>io.cratis</groupId>
  <artifactId>arc-spring-data-jpa</artifactId> <!-- or arc-spring-data-mongodb -->
  <version>${arc.version}</version>
</dependency>
```

With Gradle: `implementation("io.cratis:arc-spring-data-jpa:<version>")` or `implementation("io.cratis:arc-spring-data-mongodb:<version>")`.

Each brings the Arc Spring Boot starter and the matching Spring Data starter. Datasource, entity manager, Mongo client and repository discovery stay ordinary Spring Boot configuration. Model-bound queries and commands still need the Arc code generation set up as for any Arc Spring application.

Packages used below:

| Package | Types |
| --- | --- |
| `io.cratis.arc.artifacts` | `ReadModel`, `FromServices`, `Command`, `CommandKey` |
| `io.cratis.arc.queries` | `QueryContext`, `QueryRequest`, `QueryPage` |
| `io.cratis.arc.tenancy` | `TenantId`, `TenantContextBridge` |
| `io.cratis.arc.springdata.jpa` | everything named `Jpa…`, `DatabaseChange…`, `TransactionAwareDatabaseChangeNotifier` |
| `io.cratis.arc.springdata.mongodb` | everything named `Mongo…`, `TenantAwareMongoOperationsResolver`, `TenantMongoOperations`, `TenantContextMongoAccess` |
| `io.cratis.fundamentals.serialization` | `NamingPolicy`, `DefaultNamingPolicy` |
| `io.cratis.fundamentals.concepts` | `ConceptAs` |

`Flow.Publisher` below is `java.util.concurrent.Flow.Publisher`.

## Query a repository

Queries are static methods on the read model. `@FromServices` marks the repository as a dependency; unannotated parameters are caller arguments.

```java
@Entity
@ReadModel
public class ParcelView {
    @Id
    public String id;
    public String destination;
    public boolean delivered;

    public static List<ParcelView> all(@FromServices ParcelViewRepository parcels) {
        return parcels.findAll();
    }
}

interface ParcelViewRepository extends JpaRepository<ParcelView, String> { }
```

For MongoDB, map the model with `@Document` and Spring Data's `@Id` and extend `MongoRepository` instead; the query looks the same. Repository fragments and application query services are injected the same way.

To read the captured tenant or principal, add an exact `QueryContext` parameter anywhere in the signature and use `context.getTenantId()` (may be `null`) and `context.getTenantNamespace()`.

## Paging and sorting

Declare exact `org.springframework.data.domain.Pageable` and `Sort` parameters and return exact `Page<T>`.

```java
public static Page<ParcelView> paged(Pageable pageable, @FromServices ParcelViewRepository parcels) {
    return parcels.findAll(pageable);
}
```

- Arc fills both from the captured request: zero-based page, one sort field. They are not caller arguments, and callers cannot use the reserved parameter names `page`, `pageSize`, `sortBy` or `sortDirection`.
- Page size zero becomes an unpaged `Pageable` carrying the sort; a blank sort field becomes `Sort.unsorted()`. The `Pageable` already carries the same sort as a separate `Sort` parameter would.
- The returned `Page` becomes Arc's `QueryPage` with the content, the zero-based page number and the pre-page total. An unpaged result reports page size zero.
- Return `Page<T>`, never a list you paged yourself.

Outside generated binding, convert by hand with the static `JpaQueryRequestAdapter.toPageable(request)`, `JpaQueryRequestAdapter.toSort(request)` and `JpaQueryPageAdapter.toQueryPage(page)`; `MongoQueryRequestAdapter` and `MongoQueryPageAdapter` are identical for MongoDB. They take a `QueryRequest` and a Spring Data `Page`.

## Current state for a command

Request the mapped `@ReadModel` type as a handler parameter. Arc looks it up by the command key in the captured tenant before the handler runs.

```java
@Command
public record RedirectParcel(@CommandKey String id, String destination) {
    public void handle(Optional<ParcelView> current) {
        // empty when no row exists for id
    }
}
```

- `Optional<ParcelView>` is empty for a missing row. A plain `ParcelView` parameter makes the row required: a missing row or missing key yields one `dependencyUnavailable` validation result and the handler does not run.
- The key must already be an instance of the persistence identifier type (for a concept identifier, the concept type). It is not coerced.
- Only exact mapped types carrying `@ReadModel` are claimed. JPA entities are claimed with declared ownership, MongoDB documents as a fallback, so JPA, Chronicle or an application provider wins over MongoDB; equal claims fail startup.
- Storage failures stay exceptions; they are not turned into a missing row.
- A JPA read model must have exactly one identifier attribute.

`JpaCommandReadModelResolver.resolve(readModelType, command)` and `MongoCommandReadModelResolver.resolve(readModelType, command)` perform a direct lookup from a command instance and return the model or `null`. They have no tenant context and are only published for a fixed store; do not use them when tenants are routed.

## Observe MongoDB

Requires a replica set or sharded cluster. Inject `MongoObservableQuery` and return a publisher from the query.

```java
public static Flow.Publisher<List<ParcelView>> undelivered(
        QueryContext context,
        @FromServices MongoObservableQuery queries) {
    return MongoObservations.observe(
        queries, ParcelView.class, Criteria.where("delivered").is(false), context.getTenantId());
}
```

| Call | Returns | Use |
| --- | --- | --- |
| `MongoObservations.observe(queries, type, criteria[, tenantId])` | `Flow.Publisher<List<T>>` | Complete list after every relevant change, filtered by criteria. |
| `MongoObservations.observeList(queries, type, criteria[, tenantId])` | `Flow.Publisher<List<T>>` | Same as `observe`. |
| `MongoObservations.observeSingle(queries, type, criteria[, tenantId])` | `Flow.Publisher<T>` | First match; emits nothing while there is none. |
| `queries.observePublisher(type[, query[, tenantId]])` | `Flow.Publisher<List<T>>` | Everything, or a Spring Data `Query` with ordering and limits. |
| `queries.observe(type[, query[, tenantId]], consumer)` | `AutoCloseable` | Callback with each snapshot. |

`tenantId` is the captured tenant as a `String`. The auto-configured operations resolver serves one store and refuses a tenant, so pass a tenant only once tenant routing is configured (see Route MongoDB by tenant).

## Observe JPA

Inject `JpaObservableQuery`.

```java
public static Flow.Publisher<List<ParcelView>> all(@FromServices JpaObservableQuery queries) {
    return JpaObservations.observePublisher(queries, ParcelView.class);
}

public static Flow.Publisher<List<ParcelView>> undelivered(
        QueryContext context,
        @FromServices JpaObservableQuery queries) {
    JpaSnapshotQuery<ParcelView> query = em -> em
        .createQuery("select p from ParcelView p where p.delivered = false", ParcelView.class)
        .getResultList();
    return queries.observePublisher(ParcelView.class, query, context.getTenantId());
}
```

| Call | Returns | Use |
| --- | --- | --- |
| `JpaObservations.observePublisher(queries, type[, tenantId])` | `Flow.Publisher<List<T>>` | Every entity of the type. |
| `queries.observePublisher(type, query[, tenantId])` | `Flow.Publisher<List<T>>` | A `JpaSnapshotQuery` for predicates, ordering and fetch joins. |
| `queries.observe(type, query[, tenantId], consumer)` | `AutoCloseable` | Callback with each snapshot. |

A `JpaSnapshotQuery` receives a short-lived `EntityManager` and returns the complete list.

JPA has no change feed. Publish after each successful write to the observed entity:

```java
@Service
public class ParcelDeliveries {
    private final ParcelViewRepository parcels;
    private final DatabaseChangePublisher changes;

    public ParcelDeliveries(ParcelViewRepository parcels, DatabaseChangePublisher changes) {
        this.parcels = parcels;
        this.changes = changes;
    }

    @Transactional
    public void markDelivered(String id, String tenantId) {
        parcels.findById(id).ifPresent(parcel -> {
            parcel.delivered = true;
            parcels.save(parcel);
        });
        changes.publish(ParcelView.class, tenantId);
    }
}
```

- The entity class and tenant must equal what the observation was started with (`null` matches `null`).
- Inside a Spring transaction the notification is delivered after commit and dropped on rollback. Outside one it is delivered immediately, so publish only after the write is visible.
- Notifications are process-local and not replayed. Writes from another process are not seen; nothing polls.
- The tenant label filters notifications only. Snapshots always read through the query service's entity manager factory.
- `TransactionAwareDatabaseChangeNotifier.changesPublisher(entityType[, tenantId])` exposes the notifications themselves (`DatabaseChange` with `getEntityType()` and `getTenantId()`) as a `Flow.Publisher`.

## Sharing and callbacks

Each subscriber reads the initial snapshot, owns its subscription and releases it on cancellation. Publishers are demand-aware: request items and cancel when finished.

- Callback overloads take a `Consumer<List<T>>` and return an `AutoCloseable`; close it to stop.
- `JpaObservations.observeShared(scope, queries, type[, tenantId])` and `queries.observeShared(scope, type, query[, tenantId])` on either query service share one upstream while subscribers exist and replay the latest snapshot. They need a Kotlin `CoroutineScope` and return a Kotlin `SharedFlow`; use them only when the application already owns such a scope.

## Observation options

Declare a bean of the options type to replace the defaults. Constructor arguments are positional and trailing ones may be left out.

```java
@Bean
JpaObservationOptions jpaObservationOptions() {
    return new JpaObservationOptions(Duration.ofMillis(100));
}
```

| Type and argument order | Meaning | Constraint |
| --- | --- | --- |
| `JpaObservationOptions` 1: `coalesceWindow` | Quiet time before a burst of notifications triggers one re-read. | Not negative. |
| `JpaObservationOptions` 2: `bufferCapacity` | Pending notifications kept; the oldest is replaced when full. | Positive. |
| `MongoObservationOptions` 1: `initialReconnectDelay` | First wait after a broken stream; doubles on each failure. | Positive. |
| `MongoObservationOptions` 2: `maximumReconnectDelay` | Cap for the doubling. | At least the initial delay. |
| `MongoObservationOptions` 3: `cursorAwaitTime` | Longest server wait per cursor read. | Positive. |
| `MongoObservationOptions` 4: `bufferCapacity` | Changes queued between reader and subscriber; zero means direct handoff. | Not negative. |

## Route JPA by tenant

Without a resolver bean, a single-`EntityManagerFactory` application gets a fixed unit that serves only requests with no tenant and no namespace. For tenant-routed current state, declare one `JpaPersistenceUnitResolver`.

```java
@Bean
JpaPersistenceUnitResolver persistenceUnits(TenantStores tenantStores) {
    return new JpaPersistenceUnitResolver() {
        @Override
        public Set<Class<?>> readModelTypes() {
            return Set.of(ParcelView.class);
        }

        @Override
        public JpaPersistenceUnit resolve(String tenantId, String tenantNamespace) {
            var store = tenantStores.find(tenantId);
            if (store == null) return null;
            return JpaPersistenceUnit.builder(store.entityManagerFactory())
                .tenant(tenantId, tenantNamespace)
                .transactionManager(store.transactionManager())
                .build();
        }
    };
}
```

- `readModelTypes()` is the exact set of `@ReadModel` entities the resolver serves.
- The returned unit's tenant and namespace must equal the requested ones, and its `readModelTypes()` must contain the requested type; otherwise the lookup fails. Returning `null` also fails the lookup — an unknown tenant never reaches another store.
- `tenant(tenantId)` certifies a tenant without a namespace. `JpaPersistenceUnit.fixed(entityManagerFactory)` and `fixed(entityManagerFactory, transactionManager)` build an uncertified single-store unit. A transaction manager must use the same `EntityManagerFactory` instance; `transactionManager(…)` on the builder is optional.
- Build units once per tenant and reuse them rather than per call.
- With `cratis.arc.tenancy.required=true` the application must supply this resolver, it must claim every mapped `@ReadModel` entity, and commands without a tenant are rejected.
- Injected repositories and `JpaObservableQuery` are not routed by this resolver.

## Route MongoDB by tenant

Declare exactly one `TenantAwareMongoOperationsResolver`. It then backs current state, observations and change streams.

```java
@Bean
TenantAwareMongoOperationsResolver tenantMongo(TenantStores tenantStores) {
    return tenantId -> {
        MongoOperations operations = tenantStores.mongoFor(tenantId);
        if (operations == null) throw new IllegalArgumentException("Unknown tenant '" + tenantId + "'");
        return new TenantMongoOperations(tenantId, operations);
    };
}
```

- `TenantMongoOperations(tenantId, operations)` certifies the exact tenant; Arc rejects a certificate for a different tenant and does not retry against a default database.
- Throw for an unknown tenant.
- Once this resolver exists, current-state lookups and observations need a tenant; without it only the fixed store exists and supplying a tenant fails.
- `MongoOperationsResolver` (`resolve(tenantId)`, tenant may be `null`) is the lower-level contract observations use. Implement it directly only for an uncertified custom arrangement; it must never consult thread-local request state.
- With `cratis.arc.tenancy.required=true` startup fails unless the single tenant-aware resolver backs current state, snapshots and change streams and no other operations resolver is present.

## Tenant-bound MongoDB access

With a tenant-aware resolver configured, inject the auto-configured `TenantContextMongoAccess`. It resolves the tenant on every call, never at construction.

```java
MongoOperations operations = access.operations(TenantId.of(tenantId));
MongoCollection<ParcelView> collection = access.collection(TenantId.of(tenantId), ParcelView.class);

TenantContextBridge.withTenant(TenantId.of(tenantId), () -> {
    access.operationsForCurrentTenant()
        .remove(Query.query(Criteria.where("_id").is(id)), ParcelView.class);
});
```

| Call | Tenant comes from |
| --- | --- |
| `operations(tenantId)` / `collection(tenantId, type)` | The explicit `TenantId`. Use this in command handlers. |
| `operationsForCurrentTenant()` / `collectionForCurrentTenant(type)` | The tenant set by `TenantContextBridge.withTenant` on the current thread. |

- `TenantContextBridge.withTenant(tenantId, runnable)` (or a `Callable` to return a value) blocks the calling thread. Do not use it inside a command handler; pass the tenant explicitly there. With no tenant the ambient calls throw `IllegalStateException`.
- `operations…` returns mapped `MongoOperations` that honour `@Document`. `collection…` returns a native `MongoCollection<T>` named by the naming policy; choose it only when you deliberately need the driver.
- For a deliberate default on non-tenanted paths, declare your own bean: `new TenantContextMongoAccess(resolver, namingPolicy, TenantId.DEFAULT)`. This fills a missing tenant only; it does not rescue a tenant the resolver rejected.

## Naming policy

Native collection access names the collection through `io.cratis.fundamentals.serialization.NamingPolicy` (`getReadModelName(type)`, `getPropertyName(name)`). The default is `io.cratis.fundamentals.serialization.DefaultNamingPolicy`, which pluralizes the read-model name. Declare a bean to change it:

```java
@Bean
NamingPolicy namingPolicy() {
    return new DefaultNamingPolicy(false); // keep singular names
}
```

Use the Fundamentals types; the Arc types of the same names are deprecated. Mapped operations ignore this policy and follow `@Document`.

- `CamelCaseNamingPolicy` (same package) pluralizes and camel-cases the collection name: `ParkingPermit` is stored in `parkingPermits`. Pass `false` to skip pluralization.
- With the Chronicle integration next to the MongoDB integration, the same policy names the collection Chronicle projects each read model into, so projections write where Arc reads without configuration. The read model identifier is unaffected. An application that builds its own `ChronicleOptions` bean must pass the policy itself with `withReadModelNamingPolicy`.
- Renaming does not move data. After a policy change, replay the projection (or migrate the documents) and remove the old collection yourself.
- The policy is called on every lookup: keep `getReadModelName` cheap and deterministic.

## Store concepts

Arc registers no persistence converters. Define one concrete, stateless mapping per concept before any template, repository or tenant unit is created.

JPA ordinary attribute — an `AttributeConverter` applied with `@Convert(converter = DestinationConverter.class)`:

```java
public record Destination(String value) implements ConceptAs<String> { }

@Converter(autoApply = false)
public class DestinationConverter implements AttributeConverter<Destination, String> {
    @Override
    public String convertToDatabaseColumn(Destination attribute) {
        return attribute == null ? null : attribute.value();
    }

    @Override
    public Destination convertToEntityAttribute(String dbData) {
        return dbData == null ? null : new Destination(dbData);
    }
}
```

JPA concept identifier — a one-column `@Embeddable` used as `@EmbeddedId`, with the repository keyed by the concept (`JpaRepository<ParcelRow, ParcelId>`):

```java
@Embeddable
public record ParcelId(UUID value) implements ConceptAs<UUID>, Serializable { }

@Entity
@ReadModel
public class ParcelRow {
    @EmbeddedId
    @AttributeOverride(name = "value", column = @Column(name = "parcel_id"))
    public ParcelId id;

    @Convert(converter = DestinationConverter.class)
    public Destination destination;

    public ParcelRow() { }
}
```

Record embeddables depend on the JPA provider; verify against the provider and database in use.

MongoDB — a reading and a writing Spring `Converter` per concept, all registered in one `MongoCustomConversions` bean:

```java
@WritingConverter
public class DestinationWrite implements Converter<Destination, String> {
    @Override
    public String convert(Destination source) { return source.value(); }
}

@ReadingConverter
public class DestinationRead implements Converter<String, Destination> {
    @Override
    public Destination convert(String source) { return new Destination(source); }
}

@Bean
MongoCustomConversions mongoCustomConversions() {
    return MongoCustomConversions.create(adapter -> {
        adapter.registerConverter(new DestinationWrite());
        adapter.registerConverter(new DestinationRead());
    });
}
```

- A bare `Converter` bean is not enough; it must be in `MongoCustomConversions`. A template built by hand needs the same conversions on both its mapping context and its converter before the template is created.
- Do not write one erased converter for all `ConceptAs` types.
- For a string concept identifier use `@MongoId(FieldType.STRING)` so a 24-hex value stays a string; UUID and long concept identifiers use `@Id`. Set the client's UUID representation to standard.
- Converters are skipped for `null`. Add `@Field(write = Field.Write.ALWAYS)` when a null concept must be stored as explicit null rather than omitted.
- Give documents a no-argument constructor and public or settable fields; a loaded MongoDB document has no dirty tracking, so save it explicitly.

## Command transactions

Off by default. Enable per store:

```yaml
cratis:
  arc:
    spring-data:
      jpa:
        command-transactions-enabled: true
      mongodb:
        command-transactions-enabled: true
```

- JPA: requires the auto-configured fixed unit and a single `JpaTransactionManager` using the same `EntityManagerFactory`; otherwise startup fails.
- MongoDB: requires the auto-configured fixed resolver, a `MongoTemplate` and exactly one `MongoTransactionManager` sharing its database factory; otherwise startup fails.
- Tenant-routed stores are never enrolled.
- The scope is bound to the thread that opened it. Do the handler's persistence work synchronously in the handler; do not hand it to another thread or return an asynchronous result that completes elsewhere.
- A successful final command result commits; a failed one rolls back.
- Enabling a transaction does not publish JPA change notifications; publish them yourself.

## Replaceable beans

Declaring a bean of one of these types replaces the auto-configured one.

| Type | Replace to |
| --- | --- |
| `JpaObservationOptions`, `MongoObservationOptions` | Tune observations. |
| `JpaObservableQuery`, `MongoObservableQuery` | Bind observations to a specific entity manager factory or resolver. |
| `MongoChangeStreamSource` | Open change cursors differently: `open(documentType, tenantId, resumeToken)` returns a `MongoChangeStreamCursor` whose `next()` yields a `MongoChange` or `null` when the wait elapsed. |
| `JpaPersistenceUnitResolver`, `TenantAwareMongoOperationsResolver`, `MongoOperationsResolver` | Route stores. |
| `TenantContextMongoAccess`, `NamingPolicy` | Change fallback tenant or native naming. |

`MongoChange` carries `getOperation()` (`INSERT`, `UPDATE`, `REPLACE`, `DELETE`, `INVALIDATE`), `getCollectionName()`, `getTenantId()`, `getDocumentKey()` and `getResumeToken()`.

By default the auto-configuration wraps every `MongoDatabaseFactory` bean so rehearsal and branch reads see their read-model overlays; a bean named `arcMongoReadModelOverlays` replaces that wrapping (for example with one that wraps nothing). Wrap a factory you build yourself, such as one per tenant, with `MongoReadModelOverlays.wrap(factory)`; an unwrapped factory reads production only.

## Not supported in this SDK

- Publisher forms of JPA single-item and by-identifier observations, and of MongoDB by-identifier observation — `observeSingle` and `observeById` on the query services return a Kotlin flow. Use a list publisher with a query selecting the one item, or write that query in Kotlin.
- Implementing `DatabaseChangeNotifier` or `MongoChangeStreamWatcher` — both return a Kotlin flow; implement them in Kotlin, or replace `MongoChangeStreamSource` instead.
- Coroutine ambient tenant accessors (`operations()` and `collection(type)` without a tenant) — use the explicit-tenant or `…ForCurrentTenant` calls.
- Tenant-routed JPA observations and repositories — `JpaObservableQuery` reads one entity manager factory. Read tenant data through contextual current state, or build your own tenant-selected query service.
- Automatic JPA change detection — publish through `DatabaseChangePublisher`.
- Automatic concept converters — define them per concept as above.

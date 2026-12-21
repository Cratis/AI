# Expose an Arc query in Java

## Contents

- Declare a read model and its queries
- Method requirements
- Parameters
- Return shapes
- Route and HTTP method
- Observable sources
- Chronicle-backed read models
- Query filters
- Renderers
- Read-model interceptors
- Emission guards
- Configuration
- Run a query in process
- Not supported in this SDK

`ParkingPermit`, `PermitRepository` and the other names below are illustrative; use the application's own domain language.

## Declare a read model and its queries

Use a Gradle Java/Spring Boot project with the `io.cratis.arc` plugin, `io.cratis:arc-spring-boot-starter` and `org.springframework.boot:spring-boot-starter-webmvc`. Set `cratisArc.moduleName` to a stable module name. The Arc plugin configures Kotlin/JVM and KSP even when the application is Java: the generated performer is Kotlin.

Annotate the result type with `@ReadModel` and write each query as a public static method. KSP generates the performer and the manifest that proxy generation reads.

```java
@ReadModel
public record ParkingPermit(String id, String zone) {
    public static List<ParkingPermit> allPermits(@FromServices PermitRepository permits) {
        return permits.all();
    }

    public static @Nullable ParkingPermit permitById(String id, @FromServices PermitRepository permits) {
        return permits.byId(id);
    }

    public static Flow.Publisher<List<ParkingPermit>> permitsInZone(String zone, @FromServices MongoObservableQuery queries) {
        return MongoObservations.observe(queries, ParkingPermit.class, Criteria.where("zone").is(zone));
    }
}
```

`Flow` is `java.util.concurrent.Flow`.

## Method requirements

- The method is public, static, non-generic and not overloaded.
- Its return contains the enclosing read model. A static helper returning something else is ignored.
- An instance method on a `@ReadModel` fails compilation.
- `@Path`, `@QueryHttpMethod` or `@QueryTransport` on a method declares it a query; an invalid return then fails compilation.

## Parameters

| Parameter | Bound from |
| --- | --- |
| Unannotated | The caller, by name (case-insensitive) |
| `@FromServices` | The Spring container |
| `@CallerIdentity(CallerIdentityPart.ID)` or `USER_NAME` (non-null `String`) | The verified principal (`sub`, or `preferred_username` then the principal name); not a client argument, so a request value is discarded and a caller without the claim gets 403 |
| `QueryRequest` | The request: `getArguments()`, `getPaging()`, `getSorting()` |
| `QueryContext` | The execution context: principal, tenant, correlation |
| Spring Data `Pageable` / `Sort` | The request's paging and sorting; see `cratis-arc-page-query` (where installed) |

- `page`, `pageSize`, `sortBy` and `sortDirection` are reserved names.
- With a Jakarta `Validator` bean present, `@Valid` argument models are checked before the query runs. Direct Jakarta constraints on static Java query parameters are rejected at compile time.
- Java parameters have no defaults; mark an optional reference `@Nullable`. `request.getArguments().containsKey("zone")` distinguishes omission from a supplied null. `QueryArgumentResolver.required(args, "zone")` rejects both, while `nullable(args, "zone")` returns null for either.
- For `List<String> zones`, GET `?zones=north&zones=south` supplies two elements, not one comma-delimited string. Duplicate scalar values or keys differing only by case are malformed.
- For structured input use QUERY: `{"arguments":{"zones":["north","south"]},"paging":{"page":0,"pageSize":25},"sorting":{"field":"zone","direction":"ascending"}}`. For named maps, bind a concrete argument record with a `Map<String,String>` member via a JSON object, not flattened GET keys.
- An exact non-null `QueryContext` or `QueryRequest` may appear once each; never expose service names, principals or tenant identity as client arguments.

## Return shapes

| Return type | Result |
| --- | --- |
| `T` | One model; `null` is a successful empty answer |
| `List<T>` | A collection, paged and sorted in memory on request |
| `CompletionStage<T>` | Awaited, then treated as the inner shape |
| `QueryPage<T>` or Spring Data `Page<T>` | A page the store already cut |
| `Flow.Publisher<T>` / `Flow.Publisher<List<T>>` | A live query |
| RxJava 3 `Observable<T>`, `ObservableSource<T>`, `Subject<T>` | A live query; needs the optional `arc-rxjava3` artifact, which is not published to Maven Central (build it from source, or expose a `Flow.Publisher` instead) |

For a store page, return `new QueryPage<>(items, page, pageSize, totalMatches)` after filtering, counting, sorting and fetching only the requested rows. Do not wrap a Spring Data page in an observable return. RxJava `Observable` has no backpressure: overflow of the 64-value bridge buffer fails the stream.

`reactor.core.publisher.Flux` and `org.reactivestreams.Publisher` are rejected at compile time.

## Route and HTTP method

Without `@Path`, the route is derived from `cratis.arc.endpoints` settings. `@Path("/api/permits/by-id")` on a method, or on the class for all its queries, pins the path exactly.

`@QueryHttpMethod(QueryHttpMethodType.GET)` (or `QUERY`) sets which verb the generated client uses; on the class it is the default, on a method the override. Without the annotation the preference is `AUTO`: QUERY first, GET as fallback. The server accepts GET always and QUERY while `enable-query-http-method` is true. `@QueryTransport` declares `REQUEST_RESPONSE` or `OBSERVABLE` metadata; it does not adapt an unsupported return type. Allow QUERY in any cross-origin HTTP policy if clients will use it.

## Observable sources

| Source | Snapshot GET | Use for |
| --- | --- | --- |
| `ObservableState<T>` | 200 with the current value | State the application holds |
| Another `Flow.Publisher`, such as `SubmissionPublisher` | 202 not ready, unless `waitForFirstResult=true` | A stream with no current value |
| `MongoObservations.observe(queries, Type.class, criteria)` / `observeList` | Re-read after each change | A live list from MongoDB |
| `MongoObservations.observeSingle(queries, Type.class, criteria)` | First match | One live document by filter |
| `MongoObservableQuery.observePublisher(Type.class, query)` | Demand-aware publisher | A `Query`-based observation |
| `JpaObservations.observePublisher(queries, Entity.class)` | Re-read after change | All entities; for a scoped/custom JPQL snapshot use `queries.observePublisher(Entity.class, snapshotQuery, tenantId)` instead |

`ObservableState` holds a value and publishes each change; a slow subscriber sees only the newest value.

```java
@Component
public final class PermitSource {
    private final ObservableState<List<ParkingPermit>> permits = new ObservableState<>(List.of());

    public Flow.Publisher<List<ParkingPermit>> observe() { return permits; }

    public void publish(List<ParkingPermit> updated) { permits.set(updated); }
}
```

For a single Mongo identity, pass `Criteria.where("_id").is(id)` to `observeSingle`; no match emits nothing, not a null item. A publisher you implement must honor demand and release listeners on cancellation.

Add `io.cratis:arc-spring-data-mongodb` or `io.cratis:arc-spring-data-jpa` for the provider. Each MongoDB helper has an overload taking a `tenantId`; pass the trusted tenant and configure `MongoOperationsResolver` to select its store. JPA writers must notify `changes.publish(Entity.class, tenantId)` through `DatabaseChangePublisher` for the observed entity and tenant after a visible write (transaction-aware notifications run after commit). The tenant label does not select a JPA persistence unit. For joined views, invalidate the observed entity when a dependency changes too. For a shared JPA observation, `JpaObservations.observeShared(scope, queries, Entity.class)` replays the latest snapshot while subscribed. Callback subscriptions on either provider return `AutoCloseable`; close it when done. MongoDB observation needs a replica set or sharded cluster. Transports: SSE with `Accept: text/event-stream`; WebSocket by upgrading the query route (needs `org.springframework.boot:spring-boot-starter-websocket` on the classpath); the shared hub at `/.cratis/queries/ws` or `/.cratis/queries/sse`. A subscriber chooses `transferMode` `full` or `delta`; give list items a stable, unique identity so deltas can report replacements.

Use `?waitForFirstResult=true&waitForFirstResultTimeout=2` for a snapshot that waits at most two seconds (bounded by the host maximum). Timeout returns 408, completion without a first value returns 500. Neither means an empty list.

For multiplexed SSE, POST to `/.cratis/queries/sse/subscribe` and `/.cratis/queries/sse/unsubscribe`. Each subscription authorizes independently; unsubscribe on view disposal. `full` sends complete snapshots; `delta` sends the first snapshot then changes; omission sends both data and a change set. Missing, null or duplicate identity falls back to JSON set membership (add/remove, not replace); deltas do not express reordering.

## Chronicle-backed read models

With the Chronicle integration and the read-model types listed in the `artifacts.readModels` of `ChronicleOptions`:

- Query the stored read model with a repository or `MongoObservableQuery` as above.
- `ChronicleReadModelInterceptor` passes each listed read model through Chronicle's release operation before one-shot and observable results leave the pipeline, so compliance-protected values need no release code in the query.
- Arc adds no query API over Chronicle read models in this SDK; reading through Chronicle itself uses the Chronicle client directly.

## Query filters

Use `@Authorize(policy="PermitOffice")`, `@Authorize(roles={"inspector"}, schemes={"staff"})` or `@Roles("inspector")` for declarative admission. Use `@AllowAnonymous` only for public data. Method metadata replaces class metadata; do not combine anonymous and protected annotations on the same declaration. Scope the repository predicate to the trusted principal/tenant separately.

```java
public final class PermitOfficeFilter implements BlockingAuthorizationQueryFilter {
    @Override
    public QueryResult<?> execute(QueryContext context) {
        return context.getPrincipal().isInRole("permit-office")
            ? QueryResult.success(context.getCorrelationId())
            : QueryResult.unauthorized(context.getCorrelationId());
    }
}

@Configuration
class QueryFilters {
    @Bean
    QueryFilter permitOfficeFilter() {
        return new BlockingAuthorizationQueryFilterAdapter(new PermitOfficeFilter());
    }
}
```

This policy applies host-wide; for a single operation prefer its annotation. Arc runs only beans of type `QueryFilter`. A Java filter is not one by itself: always expose it through its adapter, or it is silently never run.

| Implement | Register as a bean through | Stage |
| --- | --- | --- |
| `BlockingQueryFilter` | `BlockingQueryFilterAdapter` | After authorization |
| `AsyncQueryFilter` (returns a `CompletionStage`) | `AsyncQueryFilterAdapter` | After authorization |
| `BlockingAuthorizationQueryFilter` | `BlockingAuthorizationQueryFilterAdapter` | Authorization, before validation |
| `AsyncAuthorizationQueryFilter` | `AsyncAuthorizationQueryFilterAdapter` | Authorization, before validation |

Filters run for snapshots and once per subscription. For a named imperative validation rule, implement `BlockingQueryValidator.getQueryName()` and `validate(request, context)` (empty list accepts; return member-specific `ValidationResult`s otherwise). Expose `new BlockingQueryValidatorAdapter(rule)` as a `QueryValidator` bean. The stage-returning equivalents are `AsyncQueryValidator` and `AsyncQueryValidatorAdapter`. Use `ModelValidator` or `ConceptValidator` for reusable server-side rules on supplied argument graphs.

## Renderers

Implement `BlockingQueryRendererFor<T>` with `queryType()` and `renderBlocking(query, current, context)` and register it as a bean. Renderers run sorted by `order()`. The built-in in-memory renderer for iterables applies only when no registered renderer matches, so a custom renderer owns sorting and paging for its type.

For a provider result already counted and paged, the renderer body can return `new QueryRendererResult(page.items(), page.paging())` where the application page carries Arc `PagingInfo`. `QueryRendererFor<T>.render` is the stage-returning alternative. Each matching stage receives the original value plus the previous stage’s result. Never page that provider result again.

## Read-model interceptors

```java
@Component
public final class UppercaseZone implements BlockingReadModelInterceptor<ParkingPermit> {
    @Override
    public Class<ParkingPermit> readModelType() { return ParkingPermit.class; }

    @Override
    public ParkingPermit interceptBlocking(ParkingPermit readModel, QueryContext context) {
        return new ParkingPermit(readModel.id(), readModel.zone().toUpperCase());
    }
}
```

Interceptors run per model instance after rendering, in `order()`, for one-shot and observable results. `InterceptReadModel<T>` is the `CompletionStage` form.

## Emission guards

Register a `BlockingObservableQueryEmissionGuard` bean (or `GuardObservableQueryEmission`, which returns a `CompletionStage`) to re-check access on every emission. Verdicts: `ALLOW` delivers, `SUPPRESS` withholds one emission, `DENY_AND_TERMINATE` sends an unauthorized terminal result and cancels.

For example, a bean of type `BlockingObservableQueryEmissionGuard` can return `ctx -> access.stillAllowed(ctx.getPrincipal(), ctx.getTenantId()) ? ObservableQueryEmissionVerdict.ALLOW : ObservableQueryEmissionVerdict.DENY_AND_TERMINATE`. Scope the guard to its intended queries. Failures deny rather than publishing unchecked data.

## Configuration

Under `cratis.arc`:

| Property | Default | Meaning |
| --- | --- | --- |
| `endpoints.route-prefix` | `api` | Prefix for conventional routes |
| `endpoints.segments-to-skip-for-route` | `0` | Leading package segments left out of routes |
| `endpoints.include-query-name-in-route` | `true` | Method name as the last segment |
| `endpoints.enable-query-http-method` | `true` | Serve QUERY beside GET |
| `observable-queries.wait-for-first-result-timeout` | `30s` | Longest wait for a first snapshot value |
| `observable-queries.keep-alive-interval` | `30s` | Idle hub ping interval; zero disables heartbeats |
| `observable-queries.connection-timeout` | `30m` | Longest SSE connection; zero disables timeout |
| `observable-queries.maximum-connections` | `1000` | Streaming connections; 503 beyond |
| `observable-queries.maximum-subscriptions-per-connection` | `100` | Hub subscriptions per connection |
| `observable-queries.outbound-buffer-capacity` | `64` | Pending frames per connection |
| `observable-queries.maximum-inbound-message-size` | `65536` | WebSocket message bytes |
| `observable-queries.overload-retry-after-seconds` | `5` | WebSocket upgrade overload retry hint; HTTP overload (503/429) uses `cratis.arc.overload-retry-after-seconds` |
| `observable-queries.web-socket-enabled` | `true` | Register WebSocket routes |
| `observable-queries.allowed-origins` | empty | Browser origins allowed on WebSocket; empty means same-origin only |

The build-time `cratisArc.endpoints` settings must equal the runtime `cratis.arc.endpoints` settings; the starter fails at startup when they differ.

## Run a query in process

`AsyncQueryPipeline` runs a `QueryRequest` through filters, the performer, renderers and interceptors and returns a `CompletionStage` of the `QueryResult`. Use it instead of calling the static method when authorization and validation must apply.

For blocking code, pass execution options built from the trusted caller and service resolver:

```java
var queryName = new FullyQualifiedQueryName("permits.ParkingPermit.permitById");
var request = new QueryRequest(queryName, Map.of("id", permitId));
QueryResult<?> answer = new BlockingQueryPipeline(pipeline).perform(request, options);
```

Use the generated fully qualified query name, not the HTTP path. Check `isSuccess()` before `getData()`; distinguish `isReady()`, `isAuthorized()`, `getValidationResults()` and `getExceptionMessages()`. `getPaging()` carries the count and page; log `getCorrelationId()` rather than exposing exception details. A successful null lookup is distinct from every rejected verdict.

For an explicit performer instead of discovery, implement `BlockingQueryPerformer` (`getDescriptor()`, `getFullyQualifiedName()`, `perform(context)`) and expose `new BlockingQueryPerformerAdapter(performer)` as `QueryPerformer`. `AsyncQueryPerformerAdapter` awaits the async counterpart. Supply matching descriptor/route metadata; do not assume a manual performer generates a client manifest.

Read `GET /.cratis/queries/health` (or QUERY) for active connection/subscription diagnostics. It contains caller identifiers and addresses; authentication is required when authentication handlers are registered. Restrict access at the host even without handlers. Use Actuator instead for container health.

## Not supported in this SDK

- No direct map query parameter or top-level map response: put the string-keyed map on a concrete model property.
- No custom HTTP query request-reader SPI: use standard binding or a separate Spring MVC endpoint for a different contract.
- No dedicated availability-filter stage: handle service availability separately from permission; do not label a provider outage unauthorized.
- No calendar-boundary or declarative watched-topic query operator: drive a cancellable publisher from a scheduler or source notifications and re-read the scoped snapshot.
- No per-method opt-in selection on `@ReadModel`: move unrelated public factories off the model. Use a dedicated result record rather than trying to override `@ReadModel` name, fields or consumed events.
- No Java static executable-constraint validation or Java default parameters: use validated argument models/validators and explicit omission handling. For shared fluent model-argument validation use a request/response QUERY, not GET or observable delivery.

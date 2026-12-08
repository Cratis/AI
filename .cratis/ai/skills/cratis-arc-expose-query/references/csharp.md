# Expose an Arc query in C#

## Contents

- Declare a read model and its queries
- Method requirements
- Common mistakes
- Return shapes
- Arguments and injected services
- Route and HTTP method
- Observable sources
- Chronicle-backed read models
- Query filters
- Renderers
- Read-model interceptors
- Emission guards
- Row narrowing
- Options
- Date-sensitive live queries
- Run a query in process
- Not supported in this SDK

`ParkingPermit`, `PermitId` and the other names below are illustrative; use the application's own domain language.

## Declare a read model and its queries

In an ASP.NET Core Arc host, reference `Cratis.Arc.MongoDB` for this example and configure its database. Import `Cratis.Arc`. Before building the app call `builder.AddCratisArc(configureBuilder: arc => arc.WithMongoDB());`; on the built app call `app.UseCratisArc();`. Enable WebSockets before that call if serving live queries. Other providers only need to supply the dependencies the query actually requests.

A read model is a type marked `[ReadModel]`. Each public static method that returns the read model, a collection of it, or a supported wrapper becomes a query. The data source and any other service arrive as method parameters.

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Cratis.Concepts;
using System.Reactive.Subjects;
using Cratis.Arc.Queries.ModelBound;
using MongoDB.Driver;

namespace Parking.Permits.Listing;

public record PermitId(Guid Value) : ConceptAs<Guid>(Value);
public record ZoneName(string Value) : ConceptAs<string>(Value);

[ReadModel]
public record ParkingPermit(PermitId Id, ZoneName Zone, DateOnly ValidUntil)
{
    public static IQueryable<ParkingPermit> AllPermits(IMongoCollection<ParkingPermit> collection) =>
        collection.AsQueryable().OrderBy(permit => permit.Id);

    public static Task<ParkingPermit?> PermitById(PermitId id, IMongoCollection<ParkingPermit> collection) =>
        collection.FindByIdAsync(id);

    public static ISubject<IEnumerable<ParkingPermit>> PermitsInZone(ZoneName zone, IMongoCollection<ParkingPermit> collection) =>
        collection.Observe(permit => permit.Zone == zone);
}
```

With the host's default route settings this maps `GET /api/parking/permits/listing/all-permits`, `.../permit-by-id?id=<value>` and `.../permits-in-zone?zone=<value>`. The route is the API prefix, the namespace segments in kebab case (minus the segments the host skips), and the method name in kebab case.

## Method requirements

- The declaring type has `[ReadModel]`.
- The method is `public static` and non-generic. Internal and private methods are never exposed.
- The method returns the declaring read model in one of the supported shapes.
- The method has no parameter of the read model's own type (nullable or not). Such a method is a fold or helper, never a query.
- The method name is unique among the read model's queries. The name, not the parameter list, identifies the query, so do not overload.

The read-model type itself may be `internal`; its query methods must still be `public`.

Every eligible method is a query by convention. When the type also holds query-shaped helpers that must stay private to the server, switch to explicit selection:

```csharp
[ReadModel(RequireQueryAttribute = true)]
public record ParkingPermit(PermitId Id, ZoneName Zone, DateOnly ValidUntil)
{
    [Query]
    public static IQueryable<ParkingPermit> AllPermits(IMongoCollection<ParkingPermit> collection) =>
        collection.AsQueryable();

    public static ParkingPermit Blank() => new(new PermitId(Guid.Empty), new ZoneName(string.Empty), default);
}
```

A marked method must be an ordinary method with value parameters (no `ref` or `out`); an invalid marker is an invalid declaration, not a way to expose an unsupported result. Adding `[Query]` to one method without `RequireQueryAttribute = true` does not hide its siblings. Under explicit selection, two marked methods with the same name are an error: rename one, or remove its marker and keep it as a helper.

The nearest `[ReadModel]` supplies the setting: the type's own declaration, shared by all its partial declarations, otherwise the closest base type's. A derived type without its own `[ReadModel]` therefore inherits explicit selection, and one with its own `[ReadModel]` starts again from the default. A nested type does not inherit it from its enclosing type; set it on each type that needs it.

## Common mistakes

- Making the query an instance method instead of `public static`.
- Placing a C# optional (default-valued) parameter before a required service parameter. Nullable alone does not make a parameter optional in C#.

## Return shapes

| Declared return type | Result |
| --- | --- |
| `T` or `T?` | One model. `null` is a successful empty answer, not a 404. |
| `IEnumerable<T>`, `List<T>`, `T[]` or another collection of `T` | A collection, returned whole. |
| `IQueryable<T>` | A collection the framework counts, sorts and pages in the provider. |
| `ISubject<T>` | A live single model. |
| `ISubject<IEnumerable<T>>` | A live collection. |
| `IAsyncEnumerable<T>` | An asynchronous stream. No frontend proxy is generated for it. |
| `Task<...>` around any of the above | Awaited first, then treated as the inner shape. |

Not discovered: a `Task` without a value, `ValueTask<T>`, a bare `IObservable<T>`, an unrelated scalar or model, and a custom envelope such as `QueryResult` or a hand-built page type. A query that returns another shape belongs on the type it returns: a summary query lives on the summary read model.

With MongoDB, materialize a fluent `Find(...)` with `ToListAsync()` before returning a collection, or return `collection.AsQueryable()` when the client pages. Let storage failures throw; never turn them into `null` or an empty list.

## Arguments and injected services

Arc classifies each parameter by its type:

| Parameter type | Bound from |
| --- | --- |
| Primitive, `Guid`, date/time, enum, `ConceptAs<T>` (nullable or not) | The caller, by name |
| Collection of those (`IEnumerable<int>`, arrays, lists) | The caller; a repeated GET key or a JSON array |
| String-keyed dictionary of those | The caller |
| Any other type the container can supply | Dependency injection |
| `CancellationToken` | The request's abort token; neither argument nor service |

- GET reads arguments from the query string, never from route values. QUERY reads them from `arguments` in the body.
- Optional: a parameter with a default value, a `Nullable<T>` value type, a concept annotated `T?`, and every reference type that is not a concept (such as `string` or a collection) whatever its nullable annotation. These receive their default or null when absent. Required: a non-nullable value type or concept without a default; when it is absent the query answers 400 with a validation error naming the argument, and the method does not run. Over HTTP an empty value (`?name=` on GET, `""` in QUERY `arguments`) is dropped and counts as omitted. To require text or a format on a string, add validation: DataAnnotations on the parameter (`[Required]`, `[RegularExpression]`), a `QueryValidator` over the query's argument model (see Query filters below), or a concept with a `ConceptValidator`.
- A supplied value that cannot convert answers 400 with a validation error naming the argument; the method does not run.
- DataAnnotations on a query parameter are enforced through metadata that Arc's source generator emits; the generator ships with the Arc package, so declare the query in a project that references it. In an assembly built without the generator they are not enforced. They check the bound value only and do not descend into the properties of an object; use a `QueryValidator` for whole-argument and cross-field rules. `[Display]` sets the argument's name in the message. `[Required]` rejects a null or omitted value, except that a non-nullable value parameter with a declared default (`[Required] int size = 10`) may be omitted: it takes its default and is not validated. The other attributes follow DataAnnotations null semantics, so an omitted nullable argument passes `[Range]`.
- Each validation entry carries `message`, `members` and `severity`. `members` holds camelCase paths such as `maximumBalance` or `items[0].name`; a failing concept is reported on the argument or member that holds it, never on `.value`.
- There is no nested-object binding. Flatten a search-criteria object into scalar parameters.
- `page`, `pageSize`, `sortBy`, `sortDirection` and the two first-result wait flags are reserved on GET (case-insensitive). Never give a caller argument one of these names: over GET it never binds, so a required parameter fails as a missing argument (400) and an optional one silently gets its default or null. Give business inputs a distinct name, and read real paging and sorting controls through `IQueryContextManager.Current`; `cratis-arc-page-query` (where installed) covers paging.
- For `string[] zones`, use `?zones=north&zones=south`; GET splits delimited values. Use QUERY `{"arguments":{"zones":["North, Annex"]}}` for a literal comma. For `Dictionary<string,int> limits` send `{"arguments":{"limits":{"north":3}}}`, not `?north=3`.
- Value types, concepts and recognized argument collections remain caller arguments even if the container can resolve them. For other reference types a service registration can change binding to injection.
- Filtering by a caller-supplied owner is not authorization. Check access separately.

## Route and HTTP method

Under `ArcOptions.GeneratedApis`, `RoutePrefix` defaults to `api`, `SegmentsToSkipForRoute` to zero, and `IncludeQueryNameInRoute` to true. If the name is disabled Arc still includes it to distinguish queries sharing a location. Match proxy generation to these settings.

`[Path]` replaces the conventional route. On a method it wins over `[Path]` on the read model. The API prefix is not prepended to an explicit path.

```csharp
[Path("/api/permits/by-zone")]
public static ISubject<IEnumerable<ParkingPermit>> PermitsInZone(ZoneName zone, IMongoCollection<ParkingPermit> collection) =>
    collection.Observe(permit => permit.Zone == zone);
```

Every query is served on GET and on HTTP QUERY (arguments in a JSON body). `[QueryHttpMethod]` chooses which one the generated client uses; it does not disable the other verb.

```csharp
[QueryHttpMethod(QueryHttpMethod.Query)]
public static IQueryable<ParkingPermit> Search(string text, IMongoCollection<ParkingPermit> collection) =>
    collection.AsQueryable().Where(permit => permit.Zone.Value.Contains(text));
```

| Value | Client behaviour | Use when |
| --- | --- | --- |
| `Get` | Arguments in the query string | The default; needs no attribute |
| `Query` | Arguments in the body, no fallback | Arguments are long or must stay out of URLs |
| `Auto` | QUERY first, GET when the path answers 405 or 501 or the request fails | A gateway may not pass QUERY and the arguments are safe in a URL |

The attribute on the read model sets the default for its queries; a method-level attribute wins. Set `ArcOptions.GeneratedApis.EnableQueryHttpMethod = false` to map GET only.

A QUERY request uses `Content-Type: application/json`, for example `{"arguments":{"text":"north"},"paging":{"page":0,"pageSize":20},"sorting":{"field":"id","direction":"asc"}}`. Permit QUERY through the gateway and CORS policy. The built-in body reader sets `Cache-Control: no-store`.

For a different verb/format implement `IQueryRequestReader`. For example, a discoverable reader for a private gateway can declare `HttpMethod => "SEARCH"`, `EndpointNamePrefix => "Search"`, `RequestBodyType => typeof(SearchEnvelope)`, `IncludeInApiDescription => false`, and `ResponseCacheControl => "no-store"`. Its `Task<QueryRequest> Read(IHttpRequestContext context, IQueryPerformer performer)` decodes the format to `new QueryRequest(arguments, paging, sorting)` using the performer's parameter metadata. Use a distinct verb; disabling the QUERY verb in generated APIs filters out all non-GET readers.

For an existing MVC contract, map an attribute-routed controller action instead, e.g. `[HttpGet("/status/permits"), AspNetResult] public IActionResult Status() => Ok(new { available = true });`. `[AspNetResult]` (namespace `Cratis.Arc`) requests native MVC responses; do not consume these as Arc query envelopes. It also bypasses read-model interception.

An ordinary controller GET that Arc wraps (no `[AspNetResult]`) turns a returned null into a failed result, not a successful absence and not a 404. Its diagnostic text shows only where exception details are exposed (Development by default) and is redacted elsewhere; do not turn on exception details to see it. To represent absence, return a collection (empty means no match), return a non-null response model that carries absence in its data, or use `[AspNetResult]` with `ActionResult<T>` returning `NotFound()` or `Ok(...)` and consume it as plain MVC. Alternatively move the read to a model-bound query, where a null `T?` is a successful no-match. Never turn storage exceptions into null or empty results.

## Observable sources

An observable query returns `ISubject<T>` or `ISubject<IEnumerable<T>>`. Prefer a provider source: it emits the current result, re-emits on change, and on MongoDB stops watching when the subscriber leaves. An EF Core observation needs an owned lifetime (below).

| Source | Emits | Notes |
| --- | --- | --- |
| `IMongoCollection<T>.Observe()` | The collection | Applies the request's paging and sorting and maintains the total count |
| `.Observe(filter)` | Matching documents | Filter is a lambda or a `FilterDefinition<T>` |
| `.Observe(filter, ignoreQueryContext: true)` | Matching documents, unpaged | For a supporting collection in a combined query, so only one source owns paging |
| `.ObserveSingle(filter)` | The first matching document | Never paged or sorted |
| `.ObserveById<T, TId>(id)` | The document with that `_id` | Never paged or sorted |
| `DbSet<T>.Observe(filter?, configure?)` | Matching entities | EF Core; applies paging and sorting |
| `DbSet<T>.ObserveSingle(filter?, configure?)` / `.ObserveById(id)` | One entity | EF Core |
| `IReadModels.Observe<T>(filter?)` | Every stored instance of a Chronicle read model | See the next section |
| A subject the application owns | Whatever it publishes | The producer owns paging, initial value and teardown |

`Observe` and `ObserveSingle` on MongoDB also accept a non-generic `FindOptions` for settings such as a timeout. `FindById` and `FindByIdAsync` are the one-shot counterparts.

MongoDB observation needs change streams: a replica set or sharded cluster. A standalone server fails with `MongoDBChangeStreamsNotSupported`. With the EF integration (`arc.WithEntityFrameworkCore()`), use `db.Permits.Observe(p => p.Zone == zone)`; its collection overload also accepts `ignoreQueryContext: true`. For an independently configured EF context, register `services.AddEntityFrameworkCoreObservation()` and call `options.AddObservation(serviceProvider)` on its options builder. EF Core observation refreshes on `SaveChanges` through an Arc-registered context, plus `LISTEN/NOTIFY` on PostgreSQL and `SqlDependency` on SQL Server; SQLite sees only in-process writes.

**An EF Core observation outlives its subscribers.** The subject owns change callbacks and a database notifier, and only completing the subject releases them. This differs from MongoDB observation, whose subject follows subscriber disposal.

- A client disconnect disposes that client's subscription only. Arc never completes the EF subject, so a query method that returns `db.Permits.Observe(...)` directly keeps its callbacks and notifier after the client has gone. A plain GET snapshot, also with `waitForFirstResult=true`, changes nothing about that.
- Default: give the observation an application-owned producer lifetime. A component the application owns creates the subject, keeps it, hands it to the query method and calls `OnCompleted()` on it when the observation is finished, at the latest on shutdown. Disposing an Rx subscription does not stop the observation.
- Never complete a shared subject because one client left: that ends the stream for every other client.
- Completion starts the cleanup; it does not wait for the notifier to be disposed. A later query failure reaches subscribers through `OnError` and ends the observation too.
- Test a disconnect, several concurrent clients and shutdown before releasing the query.

**A notification triggers a re-query; it is not a change log.** Each one re-runs the query and emits the current result, so intermediate states can be skipped, and a subscriber that joins later gets the current result, never the history. Nothing polls in place of a missing notifier. A write that bypasses `SaveChanges` on a context with Arc's interceptor (raw or bulk SQL, another process) is seen only through the provider's database notifier, which SQLite does not have. A notifier that fails to start is logged and the observation continues with in-process writes only, so prove an external write against a test database before relying on one. A change to an included relationship does not by itself refresh the root observation.

A plain GET on an observable route is a snapshot. When the subject exposes no readable `Value` property the snapshot answers 202 with `isReady: false`; add `waitForFirstResult=true` to wait, and `waitForFirstResultTimeout=<seconds>` to bound the wait (default 30 seconds; 408 when it expires). An application-owned `BehaviorSubject<T>` has a current value and answers 200.

Always add `waitForFirstResult=true` to a plain GET on a MongoDB `Observe()` query. Without it the request answers 202, never an empty collection, and can leave the database watcher that `Observe()` started running, because nothing subscribes to the subject or disposes it. With it Arc subscribes, returns the first result that the emission guards allow and disposes the subscription. A suppressed emission is skipped and the wait continues until an allowed emission, a terminal verdict (403 or 503), the timeout (408), or the source failing or completing before any allowed result (500). This waiting applies to an observable subject; an `IAsyncEnumerable<T>` snapshot runs to completion instead, leaves out suppressed items and answers 200 with the allowed ones, even when that is none.

`ObserveSingle` and `ObserveById` emit `null` when no document matches: on the first read, after the document is deleted (including removal through `[RemovedWith<T>]` on a Chronicle read model), or when an update moves it out of the filter. That is neither an error nor the end of the subscription; a later match emits a value again. The client keeps the subscription and treats `null` as absence only in a successful result: loading and a failed result are separate states. Straight after a create-and-open flow, absence means the new item has not arrived yet, so show it as pending until the first value appears.

A plain `Subject<T>` has no readable current value, even after `OnNext`; use `new BehaviorSubject<T>(initial)` only when `initial` is a genuine answer. For joined streams observe each contributing collection, re-evaluate on changes to either, and dispose all source subscriptions when the consumer leaves. Do not keep a request-scoped context in a process-wide subject.

For one live query, request its URL with `Accept: text/event-stream` or upgrade to WebSocket. For multiplexing, connect to `/.cratis/queries/ws`, then send `{"type":"Subscribe","queryId":"zone-view","revision":1,"payload":{"queryName":"Parking.Permits.Listing.ParkingPermit.PermitsInZone","arguments":{"zone":"north"},"transferMode":"delta"}}`. Alternatively open GET `/.cratis/queries/sse`; use its Connected ID in a JSON POST to `/.cratis/queries/sse/subscribe` with `connectionId`, `queryId`, `revision`, and the same payload under `request`. POST those three identifiers without `request` to `/.cratis/queries/sse/unsubscribe`. Keep control requests on the same server instance. After reconnect, subscribe afresh; do not replay an old delta against stale state.

The two SSE control POSTs answer 400 for a missing required value or an invalid revision, 404 for a connection that is unknown or belongs to another caller or another endpoint group (the cases are indistinguishable on purpose) and 200 once processed; subscribe answers 401 when the query is refused while the subscription is being established. A denial at a later emission arrives on the stream, not as a status. 200 means the request was processed, not that data arrived: read the stream for results and errors.

A hand-written hub client that can retry opts in to `Unavailable` frames (see Emission guards) by adding `supportsUnavailable=true` to the WebSocket upgrade URL or to the SSE stream GET; the server confirms with `supportsUnavailable: true` in `Connected`. The SSE subscribe POST cannot opt in. The frame is sent only for a subscription whose subscribe carried a `revision`; it carries that revision and no data. Retry that subscription alone with a higher revision and backoff. Arc's own client does this already.

The WebSocket transports use ASP.NET Core's WebSocket middleware: add `app.UseWebSockets()` to the host ahead of the Arc call that maps endpoints. Server-sent events need no extra middleware.

## Chronicle-backed read models

`[ReadModel]` makes a type queryable through Arc. It does not make Chronicle maintain it; a projection or reducer does that and writes the instances to the read-model store.

The stored instances follow the events with no bound on delay, and an Arc C# command has no setting to wait for them. For data a screen's own commands change, return an observable query. `cratis-platform-deliver-slice`, `references/eventual-consistency.md`, covers the other readers.

Default: query the stored collection through the storage provider, exactly as above (`IMongoCollection<T>` with `AsQueryable()`, `FindByIdAsync` or `Observe()`). This gives filtering, sorting, paging and live updates in the database. Arc's Chronicle integration releases protected (encrypted or personal) values on the way out through its built-in read-model interceptor, so the query needs no release code.

Use `Cratis.Chronicle.ReadModels.IReadModels` when the read must go through Chronicle instead:

| Call | Returns | Use when |
| --- | --- | --- |
| `GetInstanceById<T>(key)` | One instance | The read model is passive (not stored) and the answer must reflect every appended event, or the store must stay hidden |
| `GetInstances<T>()` | Every instance | A small set, a report or a diagnostic |
| `Materialized.GetInstances<T>(skip, take)` | A stored window | Store-agnostic skip/take without filtering or sorting |
| `Observe<T>(filter?)` | `ISubject<IEnumerable<T>>` of whole collections | A live list that must not depend on the store type; the filter runs in the client and nothing is paged |
| `Materialized.ObserveInstances<T>(skip, take)` | `IObservable<IEnumerable<T>>` | A live skip/take window; wrap it in a subject to return it from a query |
| `Watch<T>()` | `IObservable<ReadModelChangeset<T>>` | Reacting to individual changes rather than serving a list |
| `GetWatcherFor<T>()` | `IReadModelWatcher<T>` | Holding the watcher itself, to start and stop observation explicitly |
| `GetSnapshotsById<T>(key)` | The instance's history | Showing how one instance changed over time |
| `Release(instance)` / `Release(instances)` | Released copies | Data read straight from storage outside an Arc query |

```csharp
public static ISubject<IEnumerable<ParkingPermit>> LivePermits(IReadModels readModels) =>
    readModels.Observe<ParkingPermit>();
```

Collection observation requires a stored projection- or reducer-backed model; passive and event-sequence targets cannot be observed this way. Chronicle has no general query language over read models. When a read needs a field search, first consider a read model keyed for that read; otherwise query the store directly.

## Query filters

A filter runs before the query method, for snapshots and once when a subscription opens. Arc discovers implementations; resolve dependencies through the constructor.

| Interface | Runs | Use for |
| --- | --- | --- |
| `IAvailabilityQueryFilter` | First | Feature availability for the caller |
| `IAuthorizationQueryFilter` | Second | An access decision that must precede validation |
| `IQueryFilter` | Last | Cross-cutting validation or preconditions |

```csharp
using Cratis.Arc.Authorization;
using Cratis.Arc.Queries;

public class RequireTenant(ICurrentPrincipalAccessor principals) : IAuthorizationQueryFilter
{
    public Task<QueryResult> OnPerform(QueryContext context) =>
        Task.FromResult(principals.Current?.HasClaim(claim => claim.Type == "tenant") == true
            ? QueryResult.Success(context.CorrelationId)
            : QueryResult.Unauthorized(context.CorrelationId));
}
```

Read the caller through an injected `ICurrentPrincipalAccessor` (`Cratis.Arc.Authorization`). Do not use `QueryContext.AuthorizedPrincipal`: it is set only when scheme authentication selected a different principal and is otherwise `null`, so a check on it denies ordinary callers. Return `QueryResult.Success(...)` to continue, `QueryResult.Unauthorized(...)` to deny (403), and `QueryResult.WithValidationError(correlationId, member, message)` to reject input (400). Built-in filters already cover availability, the query's `[Authorize]`/`[Roles]`/`[AllowAnonymous]` declarations, DataAnnotations on parameters, and FluentValidation validators.

With the availability integration configured, `[Available<PermitServiceOnline>]` gates the read model using an application `AvailabilityBlock`, not an authorization policy. For admission require a policy with `[Authorize(Policy = "permit-read")]`, opt a deliberately public query out with `[AllowAnonymous]`, or restrict the query with `[Roles("PermitInspector")]` from `Cratis.Arc.Authorization`. Admission is decided once per operation: each hub subscribe is its own operation with its own receipt time, and a policy admits that new subscription only, never ending a stream that is already open. Time-based admission rules: `cratis-arc-authorize-request` (where installed); ending an open stream: Emission guards below. For local validation put `[StringLength(40)]` on `string text`. For a whole-argument rule on `Search(string text, IMongoCollection<ParkingPermit> collection)`, put this model and validator in the read model assembly:

```csharp
public record ParkingPermitSearchParameters(string Text);
public class PermitSearchValidator : QueryValidator<ParkingPermitSearchParameters>
{
    public PermitSearchValidator() => RuleFor(p => p.Text).NotEmpty();
}
```

Import `FluentValidation` for the rule extensions. Arc matches `{ReadModelName}{QueryName}Parameters` or `{QueryName}Parameters` by caller-argument names and types, not by DI parameters. Missing members receive type defaults, not the method's optional defaults. Without a matching model, individual argument validation does not enforce cross-field rules.

## Renderers

A renderer turns a provider-owned query object into the page and total. The built-in one handles `IQueryable<T>`. Add one only for a provider type the framework cannot page.

```csharp
public class PermitSearchRenderer : IQueryRendererFor<PermitSearch>
{
    public QueryRendererResult Execute(PermitSearch query, QueryContext queryContext)
    {
        var total = query.Count();
        var sorted = query.Sort(queryContext.Sorting);
        var items = queryContext.Paging.IsPaged
            ? sorted.Page(queryContext.Paging.Skip, queryContext.Paging.Size)
            : sorted.ToList();
        return new QueryRendererResult(total, items);
    }
}
```

`PermitSearch` and its operations are provider-specific here: count the restricted selection, then sort it and page only if paging was requested. Implement `IQueryRendererFor<T>` for one query type only. When a renderer throws inside `IQueryPipeline`, an exception type that implements `IValidationFailure` becomes a validation error and any other exception becomes a failed result. A non-streaming HTTP response reports the validation error as 400; a single-query SSE or WebSocket request receives the validation result on the stream. Do not rely on this conversion for a controller query. The query method must still return a discovered shape for the generated endpoint; a custom provider type suits controller queries and `IQueryPipeline` callers.

## Read-model interceptors

`IInterceptReadModel<T>` transforms each instance of `T` before delivery: one-shot results, observable snapshots and every stream emission. Use it to enrich, normalize, mask or decrypt. Arc discovers it; it can also be registered as a service.

```csharp
public class NormalizeZoneName : IInterceptReadModel<ParkingPermit>
{
    public Task<ParkingPermit> Intercept(ParkingPermit readModel) =>
        Task.FromResult(readModel with { Zone = new(readModel.Zone.Value.ToUpperInvariant()) });
}
```

Return a replacement; items in a collection can be intercepted concurrently, so injected collaborators must be thread-safe. Do not rely on the order of several interceptors for one model. A failing interceptor fails the result; the raw value is never sent. When the hub diffs snapshots, it compares each intercepted item with the same item in the previous admitted snapshot: the same instance is unchanged; otherwise it uses the type's own `Equals` when the type overrides it (records do), else the serialized JSON. A field that changes on every emission, such as a value derived from the clock, makes the item differ each time, so every change set the hub computes lists it as `replaced`; deliver the stable input (such as a timestamp) and derive the changing value on the client. When an emission after the first is an `ObservedCollection<T>` whose `Changes` is set, the change set comes from the items it names instead; with `Changes` null the hub diffs as above. For an ordered query with `transferMode: "delta"`, the hub sends the full snapshot instead whenever the change set cannot reproduce the new order.

Interception runs wherever Arc processes the result: model-bound queries, ordinary controller GET actions Arc wraps, observable snapshots and each live emission.

- For a wrapped controller GET, Arc picks `IInterceptReadModel<T>` by the type the action actually returns (the element type for a collection), not by the controller. A route that returns a different DTO needs an interceptor for that DTO.
- An action or controller marked `[AspNetResult]` opts out of Arc result processing, so its response gets no envelope and no interceptors. To keep masking on such a route, remove the opt-out or serve the data from a model-bound query.
- Verify the transformed output through every exposed route; a unit test of the interceptor alone does not prove a route applies it.

## Emission guards

The initial authorization filter runs when the subscription opens; do not rely on that verdict alone for long-lived access. `IGuardObservableQueryEmission` runs before every delivery, including snapshots, after interception. Arc discovers it.

```csharp
public class RequireActiveSession(ISessions sessions) : IGuardObservableQueryEmission
{
    public async Task<ObservableQueryEmissionVerdict> Guard(ObservableQueryEmissionContext context)
    {
        var sessionId = context.Principal?.FindFirst("sid")?.Value;
        return sessionId is not null && await sessions.IsActive(sessionId, context.CancellationToken)
            ? ObservableQueryEmissionVerdict.Allow
            : ObservableQueryEmissionVerdict.DenyAndTerminate;
    }
}
```

| Verdict | Effect |
| --- | --- |
| `Allow` | Deliver the result |
| `Suppress` | Withhold this emission; the subscription stays open. A subject snapshot without `waitForFirstResult=true` answers 202; with it the snapshot skips the emission and keeps waiting for an allowed one, a terminal verdict, the timeout, or the source ending first (500). An `IAsyncEnumerable<T>` snapshot leaves the item out and answers 200 with the allowed items |
| `DenyAndTerminate` | Send nothing, report unauthorized, end the subscription. A snapshot answers 403 |
| `Unavailable` | The check could not complete right now. Send nothing and end the operation; only the callers named here see a retryable failure. A snapshot answers 503 with `Retry-After: 1` and a retryable result. On the hub, a connection that opted in gets a terminal `Unavailable` for a subscription that carries a revision, and retries that subscription with backoff. Every other path (hub without opt-in or revision, single-query SSE or WebSocket) reports unauthorized |

Return `DenyAndTerminate` when access is refused. Return `Unavailable` only when the guard's own dependency (a permission or session lookup) is temporarily unreachable and the caller should retry.

Several guards: the most restrictive verdict wins (`DenyAndTerminate`, then `Unavailable`, then `Suppress`, then `Allow`). A denial stops evaluation; `Unavailable` does not, so a later guard's denial still wins. Discovery order is not a contract, so keep guards independent. A non-fatal exception thrown while constructing or running a guard counts as `DenyAndTerminate` and is logged as an error; ordinary teardown of an ended subscription is the exception described next. Every registered guard applies to every guarded delivery of every query and runs in turn until one denies; a cancellation because the subscription ended also yields `DenyAndTerminate` but is not logged. Because guards are not scoped to a query, a guard that cannot be constructed denies every emission that reaches the guards, live or snapshot (a snapshot with no readable value answers 202 without running any guard): check that its constructor dependencies are registered. `Suppress` does not move the delta baseline: the next allowed emission is diffed against the last admitted snapshot, so its change set carries the net difference since then. A withheld change that has since been reverted is not sent. When the next allowed emission states its changes (`ObservedCollection<T>` with `Changes` set), its change set holds only the items it names, so a withheld change to another item can be lost; combine `Suppress` with stated changes only where that loss is acceptable.

When access depends on mutable state, `StateAwareEmissionGuard<TState>` supplies a fail-closed implementation: override `GetKey(context)`, `Read(key, cancellationToken)` and `Decide(principal, state)`. Missing keys, missing state, read failures and rejection terminate delivery; override `OnDenied` for diagnostics. For a decision tied to the opened subscription, a filter can set `QueryContext.SubscriptionScope`; the guard reads a snapshot via `context.SubscriptionScope`.

`ISessions` is the application's own contract. The context carries `QueryName`, `Arguments`, `Principal`, `ServiceProvider`, `IsFirstEmission` and `IsSnapshot`.

## Row narrowing

Row narrowing restricts which rows of a read model a caller can get, inside the provider query, so no query on that model can return a row the caller may not see. Derive from `QueryRowNarrowing<TReadModel, TKey>`:

```csharp
public class PermitsInOwnZones(IZoneAccess access, ICurrentPrincipalAccessor principals) : QueryRowNarrowing<ParkingPermit, ZoneName>
{
    protected override Expression<Func<ParkingPermit, ZoneName>> Key => permit => permit.Zone;

    protected override bool AppliesTo(QueryContext context) =>
        principals.Current?.IsInRole("inspector") != true;

    protected override async ValueTask<IEnumerable<ZoneName>> GetAllowedKeys(QueryContext context) =>
        await access.ZonesFor(principals.Current);
}
```

When a predicate applies, Arc composes it into `IQueryable` before rendering, or filters a materialized object sequence in memory. Other shapes (including subjects) fail closed; scope live data in the producer.

`Key` selects the property to restrict on, `GetAllowedKeys` returns the values the caller may see, and the optional `AppliesTo` exempts callers. Register it with `services.AddSingleton<IQueryRowNarrowing, PermitsInOwnZones>()`. `IZoneAccess` is the application's own contract. Implement `IQueryRowNarrowing` directly only when the restriction is not a key list. `cratis-arc-authorize-request` (where installed) covers the surrounding access rules.

## Options

Bind `Cratis:Arc:Query` or set `ArcOptions.Query`:

| Option | Default | Meaning |
| --- | --- | --- |
| `KeepAliveInterval` | 30 seconds | Idle hub keep-alive; a nonpositive interval disables it |
| `AllowedWebSocketOrigins` | unset (any origin) | Once set, only same-origin, listed origins and requests without `Origin` connect; others get 403 |
| `MaxQueuedEmissionsPerSubscription` | 256 | Includes the emission in progress; overflow ends the subscription (direct: closes the connection) |

`ArcOptions.QueryHealth` (`Cratis:Arc:QueryHealth`) secures the live health feed at `/.cratis/queries/health` with `RequireAuthentication` and `Roles`. Outside Development the feed requires authentication by default.

`"AllowedWebSocketOrigins": []` in configuration leaves the option unset, so the check stays off. List at least one origin there, or assign an empty list in code to allow the application's own origin and requests without an `Origin` header, and nothing else. Arc takes the application's own origin from the `Host` header and the connection scheme as ASP.NET Core sees them: behind a reverse proxy that rewrites `Host` or terminates TLS, apply forwarded headers (`UseForwardedHeaders`) or list the public origin, otherwise the browser's own-origin connections get 403. Loopback gets no special treatment, so list a development proxy on another port. When cookie authentication is configured and the option is unset, the host logs a warning at startup; set the option in every application that authenticates browsers with cookies.

Origins must be valid origins or `*`; queue capacity must be positive. Health `Roles` accepts comma-separated alternatives and forces authentication in every environment.

`transferMode: "full"` sends full snapshots; `"delta"` sends a snapshot first and then changes; omission retains snapshots alongside subsequent changes. This contract is for subject-backed collections on the hub. Delta delivery is chosen by the subscriber, not the server: the hub compares consecutive collection results by each item's `Id` property and sends added, replaced and removed items. Give list read models a stable `Id`; without one every emission is a full list.

Comparison costs time proportional to the list. A producer that already knows which items changed (one watching a change stream, for example) states the delta instead: emit `new ObservedCollection<ParkingPermit>(items, changes)` (`Cratis.Arc.Queries`) in place of the plain list, where `items` is still the whole current list and `changes` holds one `new CollectionChange(CollectionChangeKind.Replaced, permit.Id)` per changed item (`Added`, `Replaced` or `Removed`, with the item's `Id` value). Pass `null` for `changes` when the producer does not know the delta (the initial result, a re-read): the hub then falls back to comparing that emission with the previous one. A subscription's first emission is always delivered as the whole list, whatever `changes` says. `ObservedCollection<T>` implements `IHaveKnownChanges`; implement that interface on your own collection type only when you cannot use it. The hub skips a change whose `Id` is in neither the current nor the previous list, so never state a change the list does not reflect.

## Date-sensitive live queries

A live list such as "permits expiring today" must change at midnight even when no data changes. Re-evaluate the candidates at clock boundaries:

Inject `IClockBoundaries` (namespace `Cratis.Arc.Calendar`) and create one boundary context for the subscription with `await clockBoundaries.Begin(tenant, operationZone, token)`; pass `null` for the zone to use the tenant's or application's zone. Observe the candidates without a clock-bound predicate, then:

```csharp
return collection.Observe(ignoreQueryContext: true).ReevaluateAtBoundaries(
    context,
    (permits, reading) => new ClockEvaluation<IEnumerable<ParkingPermit>>(
        [.. permits.Where(permit => permit.ValidUntil == reading.Today)],
        LocalDateChanges.NextLocalDateChange(reading.Zone, reading.Instant)));
```

Use a bounded candidate set: the calendar predicate must see all candidates before any paging. The evaluation returns the answer and the next instant at which the clock alone could change it, or `null` when it cannot. That instant must be later than `reading.Instant`; use the zone-aware helper, because adding 24 hours is wrong across daylight-saving changes. The zone is resolved once per subscription. In a spec, advance the registered `FakeTimeProvider` past local midnight and assert a new emission without a database write. Use this only when the result depends on the current local date; otherwise return the provider subject directly.

For a one-off business date in a query or command, inject `IApplicationCalendar` and pass the instant yourself; it never reads a clock:

```csharp
ClockReading reading = await calendar.Read(timeProvider.GetUtcNow(), tenant, null, token);
DateOnly today = reading.Today;
```

`reading.DateOf(instant)` gives the local date of another instant; `Today.AddDays(-1)` steps calendar days. The zone is the operation's own when one is passed, else the tenant's, else `Calendar:TimeZone`. Arc never takes a zone from the request. When tenants have different zones, add a class implementing `ICanProvideTenantCalendar`; it is discovered automatically:

```csharp
public class TenantZones(ITenantSettings settings) : ICanProvideTenantCalendar
{
    public async ValueTask<string?> Provide(TenantId tenant, CancellationToken token) =>
        (await settings.For(tenant, token))?.TimeZone; // an IANA id, or null for the application zone
}
```

`ITenantSettings` stands for the application's own lookup. A zone that is not an IANA id throws `TimeZoneIsNotAnIanaZone`; nothing falls back to UTC. An evaluation whose next boundary is not later than `reading.Instant` ends the live subject with `ClockBoundaryIsNotInTheFuture`. The host needs time-zone data (`tzdata` in a container).

## Run a query in process

`IQueryPipeline.Perform(queryName, arguments, paging, sorting, serviceProvider)` runs a query by its fully qualified name through the same filters, renderer and interceptors as HTTP and returns a `QueryResult`. Calling the static method directly skips all of them, so it proves the read logic but not discovery, binding or authorization.

For example, `var result = await pipeline.Perform(queryName, arguments, Paging.NotPaged, Sorting.None, scopedServices, token);`. Use `result.Data` and `result.Paging` only after `IsSuccess`. Check `IsAuthorized` and `AuthorizationFailureReason`, `IsValid` and `ValidationResults`, `HasExceptions` and `ExceptionMessages`, and `IsRetryable` before treating `!IsReady` as pending. Record `CorrelationId` when diagnosing failures; a ready null or empty answer is not a retry signal.

## Not supported in this SDK

- No `id`/`consumes`/field-type metadata on `[ReadModel]`: model CLR properties explicitly, keep a stable `Id` for delta delivery, and configure event consumption on the projection or reducer.
- No presence-preserving flag on a model-bound parameter. Use a separate explicit criterion when “omitted” differs from “use this default”. No arbitrary nested DTO binding: use scalar arguments or an MVC action for that contract.
- No declarative watch/topic list on a query. Compose provider observations or return a subscription-owned subject that emits refreshed data on notifications.
- No model-bound attribute to force a transport independently of result type, or built-in counted-page return wrapper for these methods. Return a supported subject for live delivery or `IQueryable<T>` for provider paging.
- No observable query in an ahead-of-time compiled host unless its element type is registered. Arc's source generator (it ships with the Arc package) does that for each model-bound query returning `ISubject<T>` or `IAsyncEnumerable<T>` in the project it builds, and is the supported way to register. An unregistered element type fails there with `MissingObservableQueryElementType`, naming the type. The registration alone does not make the whole application ahead-of-time compatible.
- No per-caller hub quotas or frame-byte limits in `QueryOptions`. Bound emissions there and enforce additional connection and request limits at the host or gateway.

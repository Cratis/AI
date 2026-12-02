# Page a Java read model

## Let the repository own the window

Start with an existing KSP-generated Arc `@ReadModel` query. Add `io.cratis:arc-spring-data-jpa` or `io.cratis:arc-spring-data-mongodb` for the configured store. Spring Boot must discover the repository; injecting it does not select a tenant. Names are illustrative. Inside the read model, expose a public static method:

```java
public static Page<Ticket> open(QueryContext context, Pageable pageable,
                                @FromServices TicketRepository tickets) {
    var request = context.getRequest();
    var field = request.getSorting().getField();
    if (!field.isBlank() && !field.equals("id")) throw new IllegalArgumentException();
    if (pageable.isUnpaged() || pageable.getPageSize() > 100) throw new IllegalArgumentException();
    var ordered = pageable.getSort().isSorted() ? pageable :
        PageRequest.of(pageable.getPageNumber(), pageable.getPageSize(), Sort.by("id"));
    return tickets.openVisibleTo(context.getTenantId(), context.getPrincipal(), ordered);
}
```

`Page`, `Pageable`, `PageRequest` and `Sort` are Spring Data domain types. Arc supplies `Pageable` and optionally `Sort` from the request, not caller arguments. The application repository must scope both rows and count to the same authorized selection and fail closed without a required tenant. Here `id` is unique. Return exact `Page<Ticket>` (or `CompletionStage<Page<Ticket>>`); Arc converts the provider's content, number, size and total, without sorting or slicing again. Unpaged Spring pages map to page and size zero.

## Controls and result

GET `?page=1&pageSize=2&sortBy=id&sortDirection=desc` requests the second pair in descending order. The equivalent QUERY body is `{"arguments":{},"paging":{"page":1,"pageSize":2},"sorting":{"field":"id","direction":"desc"}}`. Do not declare these controls as business arguments. Missing page and size default to zero; negative or malformed integers are rejected. Size zero means no limit. Blank field means no sort. Direction defaults to ascending; `asc`/`ascending` and `desc`/`descending` are case-insensitive.

Read `request.getPaging().getPage()` / `getPageSize()` and `request.getSorting().getField()` / `getDirection()`, or receive `QueryRequest` directly. For a programmatic request use `new QueryPaging(1, 2)` and `new QuerySorting("id", QuerySortDirection.DESCENDING)`; the opposite direction is `ASCENDING`. `QueryPaging.UNPAGED` and `QuerySorting.UNSORTED` are the no-control values. Arc query types are in `io.cratis.arc.queries`.

On the wire `paging.page` is the zero-based index, `size` is the page size, `totalItems` is the filtered count before limiting, and `totalPages` is the count divided by size rounded up (zero for size zero, capped at `Integer.MAX_VALUE`). Three matches with size two give one row on page one, total three and two pages.

## Explicit adapters and provider pages

When a repository bridge takes a `QueryRequest` instead of an injected `Pageable`, after the same policy checks:

```java
var pageable = JpaQueryRequestAdapter.toPageable(request);
var page = tickets.openVisibleTo(context.getTenantId(), context.getPrincipal(), pageable);
return JpaQueryPageAdapter.toQueryPage(page);
```

Supply a stable fallback order when the request is unsorted. `JpaQueryRequestAdapter.toSort(request)` produces just the Spring `Sort`; `toPageable` retains sorting even when unpaged. Use `io.cratis.arc.springdata.jpa` for these static adapters; Mongo's equivalents in `io.cratis.arc.springdata.mongodb` are `MongoQueryRequestAdapter.toSort`, `.toPageable`, and `MongoQueryPageAdapter.toQueryPage`.

For another store return `new QueryPage<>(rows, paging.getPage(), paging.getPageSize(), matchingCount)` with the ordered window and full `long` count. Arc copies the list; page, size and count must be nonnegative. Never infer the count from window length.

## Bounded collections and observations

For small, complete selections `return List.of(new Ticket("a"), new Ticket("b"));` gives Arc an `Iterable` to count, optionally sort, then slice. Sort on comparable public record components, field-backed bean properties or public instance fields. Unknown/private keys can fail; serializer visibility is not a sort policy. Validate the key before returning rows.

For live bounded data, declare `Flow.Publisher<List<Ticket>>` (`java.util.concurrent.Flow`) and return e.g. `tickets.observeVisible(context)` from the static query. Emit the complete authorized replacement list on each change; rendering reapplies the subscription's controls. Resubscribe with the new controls on navigation. Do not emit a delta or an already-cut list as a snapshot.

## Custom rendering

When a performer supplies a custom source, register a `QueryRendererFor<T>` Spring bean. For example, a `BlockingQueryRendererFor<TicketSelection>` can implement:

```java
public Class<TicketSelection> queryType() { return TicketSelection.class; }
public int order() { return 10; }
public QueryRendererResult renderBlocking(TicketSelection selection, QueryRendererResult current,
                                          QueryContext context) {
    var p = selection.readAuthorizedPage(context);
    return new QueryRendererResult(p.getItems(), new io.cratis.arc.results.PagingInfo(
        p.getPage(), p.getPageSize(), p.getTotalItems()));
}
```

For asynchronous storage implement `render(query, current, context)` returning `CompletionStage<QueryRendererResult>`. Matching uses the original value's assignable type; stages run in ascending `order()` (default zero), registration order for ties. Transform `current.getData()` when chaining projections. Any matching chain replaces the automatic iterable fallback. Explicitly register `QueryableQueryRenderer` after a filtering stage if its current iterable still needs counting/sorting/paging; never append it to a provider-cut page.

## Not supported in this SDK

- Automatic iterable paging on Java arrays — return the complete bounded `List` instead.
- Automatic sort allow-list, stable tie-breaker or application-specific size cap in the Spring request adapters — enforce them before repository execution; reject unpaged requests where full reads are unsafe.
- React paging hooks in Java — use the generated collection proxy in the frontend, not in the repository (see `cratis-arc-generate-proxies`).

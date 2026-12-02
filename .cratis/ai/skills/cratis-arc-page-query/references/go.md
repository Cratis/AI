# Page a collection query in Go

## MongoDB: return a selection, not rows

Start with an authorized Arc query, a configured MongoDB driver v2 client, and a pipeline that verifies tenant membership. Use `github.com/cratis/arc.go/queries`, `github.com/cratis/arc.go/execution`, the separate `github.com/cratis/arc.go/integrations/mongodb` module and `go.mongodb.org/mongo-driver/v2/bson`. Names are illustrative.

```go
type Ticket struct {
    ID   string `json:"id" bson:"_id"`
    Open bool   `json:"open" bson:"open"`
}

func (Ticket) OpenTickets(context.Context, queries.NoArguments) (mongodb.Find[Ticket], error) {
    return mongodb.Find[Ticket]{Filter: bson.D{{Key: "open", Value: true}}}, nil
}
```

Bind the exact database base name and collection name. The named struct needs a nonnullable scalar BSON `_id`. `SortFields` allows top-level scalar JSON names, mapped to storage names; never take BSON paths or predicates from the request. Register the exact selection-to-slice renderer before building the registry:

```go
tickets, err := mongodb.NewCollection[Ticket](client, mongodb.CollectionOptions{
    Database: "dispatch", Name: "tickets", Ownership: mongodb.ApplicationOwned,
    SortFields: []queries.SortField{"id"},
})
if err != nil { return err }
r, err := mongodb.NewRenderer(tickets, mongodb.RendererOptions[Ticket]{
    RowFilter: func(_ context.Context, q queries.QueryContext) (bson.D, error) {
        p := q.Principal()
        if !p.IsAuthenticated() || p.ID() == "" { return nil, errors.New("missing subject") }
        return bson.D{{Key: "ownerId", Value: p.ID()}}, nil
    },
})
if err != nil { return err }
err = queries.RegisterRenderer[mongodb.Find[Ticket], []Ticket](registry,
    func(context.Context, *execution.Scope) (queries.Renderer[mongodb.Find[Ticket], []Ticket], error) { return r, nil })
if err != nil { return err }
return queries.Register[Ticket](registry, "OpenTickets", queries.Function(Ticket{}.OpenTickets))
```

`RowFilter` is mandatory: nil predicate fails; an explicit `bson.D{}` permits all admitted rows. The renderer ANDs it with the selection, counts within the tenant, then sorts and windows in MongoDB. The default order and tie-breaker are `_id` ascending (no tie-breaker needed for a requested `_id` order). Unknown active sorts fail with `queries.SortingError`. Count and find are separate reads, not a snapshot across writes.

Use `RendererOptions` limits to reject excess, not silently truncate: `MaxItems` defaults to 1,000 (page size or unpaged matches), `MaxBSONBytes` to 16 MiB retained, `Timeout` to ten seconds. For a tighter budget set e.g. `MaxItems: 200, MaxBSONBytes: 2 << 20, Timeout: 3*time.Second`. For `mongodb.ChronicleOwned`, also supply `Release: releaseTickets` with signature `func(context.Context, []bson.Raw) ([]Ticket, error)` to perform Chronicle release on complete documents before publication. Preserve count, order and identities; use only approved cleartext fields for filtering/sorting. Application-owned bindings reject `Release`.

## Request and result

* GET `?page=1&pageSize=2&sortBy=id&sortDirection=asc`: any parsed int32 size activates paging; missing/malformed size does not. Missing/malformed page becomes zero. Both sort controls must be nonempty. Duplicate controls (even case variants) fail.
* QUERY `{"arguments":{},"paging":{"page":1,"pageSize":2},"sorting":{"field":"id","direction":"asc"}}`: use integer int32 tokens; only positive size activates paging. A nonempty field with absent/null direction defaults to ascending. Both transports accept `asc`/`ascending` and `desc`/`descending` case-insensitively.
* With three visible open tickets ordered A, B, C, expect only C and `paging: {"page":1,"size":2,"totalItems":3,"totalPages":2}`. In Go inspect `result.Details().Paging` and its `TotalPages()` method. Unpaged output has zero paging metadata. If totals include closed or hidden tickets, repair the count predicate, not the displayed page.

## Other stores and bounded slices

If the repository already cuts a page, register a `queries.WithParameters` performer, not a renderer on the returned page:

```go
queries.WithParameters(func(ctx context.Context, _ queries.NoArguments, p queries.Parameters) (queries.Page[Ticket], error) {
    rows, total, err := repo.OpenTicketWindow(ctx, p.Paging, p.Sorting)
    if err != nil { return queries.Page[Ticket]{}, err }
    return queries.Page[Ticket]{Items: rows, TotalItems: total}, nil
})
```

Implement `OpenTicketWindow` against the authorized selection. Count it before ordering; map `Sorting.Field` to permitted columns, using `Sorting.Direction` (`queries.Unspecified`, `queries.Ascending`, `queries.Descending`), and end the order with a unique key. `Paging.Validate()` checks active `Page >= 0` and `Size > 0`; enforce resource limits separately. Only when `IsPaged` use `Skip()` and `Size`; `Skip()` clamps the product to MaxInt32, so reject offsets beyond that range if exact addressing matters. Otherwise return all matches or reject. Arc does not window `Page` again.

For a reusable custom selection, adapt its executor instead: `queries.RendererFunc[Selection, []Ticket](renderTickets)`. Implement `renderTickets(ctx context.Context, s Selection, q queries.QueryContext) (queries.RendererResult[[]Ticket], error)` using `q.Parameters()` and the same count/window policy; return `queries.RendererResult[[]Ticket]{Data: rows, TotalItems: total}` on success. Register the exact types as above; use `queries.WithRenderer` on one registration for a query-specific renderer.

For **bounded, already authorized** in-memory data construct the renderer below and check `err`. Register it as `queries.Renderer[[]Ticket, []Ticket]` using the same factory pattern. Supply input in stable default order; it copies membership (not models), counts, stable-sorts and windows. Comparators must be concurrent-safe and nonmutating. Only declared columns or their initial-capital aliases sort; unknown active fields yield `SortingError`.

```go
r, err := queries.NewSliceRenderer(queries.SortColumn[Ticket]{
    Field: "id", Compare: func(a, b Ticket) int { return strings.Compare(a.ID, b.ID) },
})
```

## Live pages

Use a change-stream-capable MongoDB deployment and an application-lifetime `watcher, err := mongodb.NewWatcher(lifetime, client, mongodb.WatcherOptions{})`. Check construction errors; close the watcher before disconnecting the borrowed client. In a `queries.RegisterObservable[Ticket, queries.NoArguments, mongodb.Find[Ticket]]` performer, return `mongodb.Observe(watcher, tickets, selection)` using the same binding, trusted `Find` and renderer. After the cursor opens, the source emits a selection initially and again on invalidation; rendering repeats the authorized count and window. It has no current snapshot: a non-waiting snapshot can be pending. Change a matching ticket and check both membership and total; subscribe with new controls when navigating.

## Not supported in this SDK

* Automatic paging/counting/sorting of a bare slice — opt into the slice renderer or return a store-cut `queries.Page`.
* An arbitrary page DTO as a provider paging contract — use `queries.Page[T]` or register a renderer for the exact source type.
* React paging hooks in Go — use the generated collection proxy in the frontend or send the wire controls above. Do not load the whole result and slice it in the client.

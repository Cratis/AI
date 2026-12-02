# Bind a Go query to MongoDB

Add `github.com/cratis/arc.go/integrations/mongodb` to the server module. Use `queries` from `github.com/cratis/arc.go/queries` and `bson`, `mongo`, and `mongo/options` from `go.mongodb.org/mongo-driver/v2`. Names below are illustrative.

## Bind the writer's coordinates

At startup, supply a deployment-configured `*mongo.Client` (for example `mongo.Connect(options.Client().ApplyURI(uri))`; check the error). The host owns TLS, credentials, topology discovery, retries, pool limits and disconnection. Use verified TLS and read-only credentials for queries. Configure direct connection only for an intentional single-server connection, not to enable change streams.

```go
type Parcel struct {
    ID    int32  `json:"id" bson:"_id"`
    Depot string `json:"depot" bson:"Depot"`
    Ready bool   `json:"ready" bson:"Ready"`
}

func bindParcels(client *mongo.Client) (*mongodb.Collection[Parcel], error) {
    return mongodb.NewCollection[Parcel](client, mongodb.CollectionOptions{
        Database: "Dispatch", Name: "Parcels", Ownership: mongodb.ApplicationOwned,
        SortFields: []queries.SortField{"depot"},
    })
}
```

`NewCollection` validates and copies the binding without I/O. `Database`, `Name` (exact case, no pluralization), and `Ownership` are required. `mongodb.DatabaseName("Dispatch", tenant)` resolves NotSet/Default to `Dispatch`, otherwise `Dispatch+<tenant>`; the resolved database must fit 63 UTF-8 bytes. Prevent case-only tenant collisions. Selection is not membership: build the query pipeline with `RequireTenant: true` and a trusted `Membership` for tenant data; never derive placement from query arguments.

## Map stored values

Use a named struct, explicit JSON names on every field and a nonnullable scalar `_id`. Absent a BSON override, the storage name is the exact JSON name. Only `omitempty` is supported, not on `_id`. Use explicit nested named structs, pointers for nullable values and slices for arrays (nil slice writes an empty array). Missing ordinary fields decode to zero; null nonpointer scalars fail. Unknown stored fields are ignored. Duplicate keys fail typed decoding.

Fundamentals concepts use validated scalar representations; a legacy single `Value`/`value` wrapper can be read. UUID uses subtype 4 network bytes, not subtype 3. `time.Time` stores UTC milliseconds, DateOnly UTC noon, TimeOnly epoch plus milliseconds, TimeSpan invariant text. `int` through `int32` store Int32, `int64` and unsigned through `uint32` store Int64, `uint`/`uint64` store exact Decimal128 integers. Numeric conversion rejects overflow and fractional-to-integer reads. For a separate native handle needing this mapping, use `registry, err := mongodb.NewRegistry(reflect.TypeFor[Parcel]())` and install it with `options.Collection().SetRegistry(registry)` after checking the error; do not mutate it concurrently. The typed binding already installs its own registry.

## Register a selection and its renderer

```go
func (Parcel) ReadyForPickup(context.Context, queries.NoArguments) (mongodb.Find[Parcel], error) {
    return mongodb.Find[Parcel]{Filter: bson.D{{Key: "Ready", Value: true}}}, nil
}

func parcelRenderer(parcels *mongodb.Collection[Parcel]) (*mongodb.Renderer[Parcel], error) {
    return mongodb.NewRenderer(parcels, mongodb.RendererOptions[Parcel]{
        RowFilter: func(_ context.Context, q queries.QueryContext) (bson.D, error) {
            if !q.Principal().IsAuthenticated() || q.Principal().ID() == "" {
                return nil, errors.New("verified subject required")
            }
            return bson.D{{Key: "OwnerID", Value: q.Principal().ID()}}, nil
        },
        MaxItems: 200, MaxBSONBytes: 2 << 20, Timeout: 3 * time.Second,
    })
}
```

Manually register `queries.RegisterRenderer[mongodb.Find[Parcel], []Parcel]` with a factory taking `(ctx context.Context, scope *execution.Scope)`: get the binding from the admitted scope's resources using `execution.ResourcesAs`, then return `parcelRenderer(binding)`. Register `queries.Register[Parcel](registry, "ReadyForPickup", queries.Function(Parcel{}.ReadyForPickup), queries.WithAuthorization[queries.NoArguments](metadata.Authorization{}))`. Check both registration errors. Use per-query `queries.WithRenderer` when the same type has several bindings.

Arc invokes `renderer.Execute(ctx, selection, queryContext)` after admission. `Find.Filter` is trusted BSON using storage names; use `bson.D{{Key: "_id", Value: id}}` for an identity selection (result still a slice). Nil selection predicate means all candidates. The mandatory `RowFilter` is ANDed before count and page; nil denies, explicit `bson.D{}` admits every candidate. Never accept raw Mongo operators from callers. Index for the combined predicates and sort. `SortFields` allowlists top-level scalar JSON names; Arc maps them to BSON names and adds `_id` for deterministic ties. Count and window use primary/majority and simple collation but are not atomic. Do not page again in memory.

Zero renderer limits mean 1000 items, 16 MiB raw BSON, ten seconds for the operation; cursor cleanup has a separate five-second budget. Overflow fails rather than truncates. For `Ownership: mongodb.ChronicleOwned`, provide `Release: releaseParcels` where the application implements `func(context.Context, []bson.Raw) ([]Parcel, error)` using authorized Chronicle release. Input is complete copied BSON including ciphertext and lineage; do not mutate or retain it. Preserve count, order and identities or publish nothing (including totals). Only filter/sort approved cleartext fields. Release is forbidden for application-owned rows. Both callbacks must honor cancellation and tolerate concurrent calls.

## Observe invalidations

Create `watcher, err := mongodb.NewWatcher(lifetime, client, mongodb.WatcherOptions{MaxDatabases: 8, MaxSubscribers: 128, MaxSubscribersPerQuery: 12, Buffer: 4, MaxFilterBytes: 8192, OpenTimeout: 4*time.Second, CleanupTimeout: 2*time.Second})` once per borrowed client with an application lifetime. Check the error. Zero settings respectively mean 32 databases, 1024 subscribers, 64 per database/collection/query, 16 queued invalidations, 64 KiB frozen filter, ten seconds to open and five seconds to clean up.

```go
func readyChanges(w *mongodb.Watcher, parcels *mongodb.Collection[Parcel]) (observable.Source[mongodb.Find[Parcel]], error) {
    return mongodb.Observe(w, parcels, mongodb.Find[Parcel]{Filter: bson.D{{Key: "Ready", Value: true}}})
}
```

Register the source factory with `queries.RegisterObservable[Parcel, queries.NoArguments, mongodb.Find[Parcel]]` and the renderer for that exact binding. A replica set with database change-stream privileges is needed. Waiting/streaming opens a shared cursor per resolved database before the initial baseline; non-wait snapshots stay pending. Collection changes trigger authorized re-rendering, not delivery of raw documents. Slow-subscriber overflow ends that subscription. On `mongodb.ErrResnapshotRequired`, close and reopen after cleanup for a fresh baseline; there is no in-place resume. Drain observations, call `watcher.Close(ctx)`, then disconnect the client.

## Not supported in this SDK

- No automatic collection discovery, convention packs, polymorphic/interface fields, arbitrary maps or custom BSON hooks on shared models. Declare exact tags and supported concrete shapes or use an application-owned driver mapping outside this binding.
- No Arc named-sink discovery, tenant server/database resolver, connection directory/template, credential resolver/cache or schema-purpose selector. Match each writer explicitly with a host-configured client and binding; if placement differs from `DatabaseName`, use a separately authorized application adapter. Do not fall back across tenants.
- No native collection escape hatch, command model resolver, writes, indexes, aggregation or joined observation on `Collection[T]`. Use the driver under checked placement for application-owned operations; never write projection output. For joins, use an owned combined projection or request fresh authorized snapshots.
- No Arc relational provider, ORM context, upsert/change notification or Neo4j session binding. Query through the owning service or an application-owned scoped driver with equivalent tenant and row checks.

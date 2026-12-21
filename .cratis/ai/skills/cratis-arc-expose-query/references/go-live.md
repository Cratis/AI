# MongoDB and live hosting in Go

Use `github.com/cratis/arc.go/integrations/mongodb` for a server-owned MongoDB selection. Bind the same client, typed collection and renderer for both the initial read and subsequent invalidations. A change stream requires a replica set or sharded cluster. The model needs a nonnullable scalar BSON `_id`; collection and base database names are explicit.

```go
collection, err := mongodb.NewCollection[ParkingPermit](client, mongodb.CollectionOptions{
    Database: "parking", Name: "permits", Ownership: mongodb.ApplicationOwned,
    SortFields: []queries.SortField{"zone"},
})
if err != nil { return err }
renderer, err := mongodb.NewRenderer(collection, mongodb.RendererOptions[ParkingPermit]{
    RowFilter: permittedRows, // func(context.Context, queries.QueryContext) (bson.D, error)
})
if err != nil { return err }
watcher, err := mongodb.NewWatcher(appLifetime, client, mongodb.WatcherOptions{})
if err != nil { return err }
// The host owns watcher.Close(cleanupCtx), including on setup failure.
type Selection = mongodb.Find[ParkingPermit]
return queries.RegisterObservable[ParkingPermit](builder, "InZone", queries.Function(
    func(ctx context.Context, a InZoneArguments) (observable.Source[Selection], error) {
        return mongodb.Observe(watcher, collection, Selection{Filter: bson.D{{Key: "zone", Value: a.Zone}}})
    }), queries.WithRenderer[InZoneArguments](func(context.Context, *execution.Scope) (queries.Renderer[Selection, []ParkingPermit], error) {
        return renderer, nil
    }), queries.WithAuthorization[InZoneArguments](metadata.Authorization{}))
```

`bson` is the MongoDB Go driver v2 BSON package. Never accept raw Mongo syntax from the caller. The mandatory `RowFilter` is ANDed with the query predicate: nil denies; explicit empty `bson.D{}` permits all visible rows. `Observe` has no current value; after the cursor opens it emits a selection, then emits again on namespace invalidations. The renderer reads again, it does not send change-stream documents to clients. A snapshot-only performer can instead return the same `Find` with the same renderer. Count and find are not atomic.

For `ChronicleOwned`, supply `RendererOptions.Release(ctx, rawDocs)` as a callback that performs the owning service's compliance release on complete copied BSON and returns exactly the same identities/order/count. Only filter or sort on approved cleartext fields. Release is forbidden for `ApplicationOwned`. Default renderer bounds: `MaxItems` 1000, `MaxBSONBytes` 16 MiB, `Timeout` ten seconds.

## Transport and budgets

Prefer the generated observable client. Direct SSE and WebSocket send full results. On the multiplexed hub, SSE uses companion POST subscribe/unsubscribe controls with connection and query IDs (or, with `arc.ObservableOptions{SingleRequestSubscribe:true}`, one base64url `GET …/sse?subscribe=` carries the first subscription from trusted origins); WebSocket sends control frames. Cancel/unsubscribe when leaving the view. An omitted transfer mode uses legacy full data plus changes for identifiable collections. `transferMode: "full"` suppresses changes; `"delta"` starts with a full result then reports changes against acknowledged deliveries. Identity is not an authorization rule. Without identity, expect full data.

Set only the limits you mean to change, e.g. `arc.Options{Observable: arc.ObservableOptions{MaxConnectionsPerOwner: 4}}`. Zero selects defaults:

| Field | Boundary and default |
| --- | --- |
| `MaxObservations` | Application observations/subscriptions, 1024 |
| `MaximumWait` | First-result budget, 5 min |
| `CloseGrace` | Initial stream cleanup, 5 s; shutdown must join outstanding cleanup |
| `WriteTimeout` | Each streaming write/flush, 10 s |
| `MaxConnections` | Hub connections/application, 256 |
| `MaxConnectionsPerOwner` | Connections per verified owner, 8 |
| `MaxSubscriptions` | Outstanding operations/connection, 64 |
| `MaxOpenings` | Concurrent openings/application, 32 |
| `MaxOpeningsPerConnection` | Concurrent openings/connection, 4 |
| `MaxQueryIDs` | Retained IDs/connection, 1024 without eviction |
| `MaxOutboundJobs` | Pending and in-flight frames/connection, 64 |
| `MaxQueuedBytes` | Retained frames/connection, 32 MiB |
| `MaxStreamingBytes` | Retained hub frames/application, 256 MiB |
| `KeepAliveInterval` | Heartbeat, 30 s |
| `ConnectionLifetime` | Hub connection lifetime, 12 h |
| `AllowedOrigins` | Exact additional origins beyond same-origin; no wildcards |
| `AnonymousOwner` | Optional verified session ownership callback; default random HttpOnly cookie per anonymous SSE connection, not authentication |

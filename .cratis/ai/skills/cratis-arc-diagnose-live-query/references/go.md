# Trace an observable query on an Arc Go host

Use the running `github.com/cratis/arc.go` application, its registered observable query's route and fully qualified name, and the failing caller's credentials and tenant. Names below are illustrative. Start with direct SSE; only inspect the hub if the direct route delivers the matching write.

## Separate the source from the query pipeline

A performer registered with `queries.RegisterObservable` returns an `observable.Source[T]`. Probe the **same source instance for the reader's tenant**, not another newly constructed state. In a bounded test context, the following sequence on an `observable.NewState` source separates initial replay from publication (check each returned error before continuing):

```go
stream, err := state.Open(ctx)
if err != nil { return err }
defer stream.Close(context.Background())
if _, err := stream.Next(ctx); err != nil { return err } // current value
if err := state.Publish(ctx, changed); err != nil { return err }
got, err := stream.Next(ctx) // assert the changed identity here
```

`NewState` seeded with an empty slice is ready. `NewPendingState` has no initial value; publish before the first `Next`. `NewSubject` does not replay earlier publications. For a storage-backed source, perform the real write instead of injecting a value: confirm the reader's store contains it and the watcher notifies this source. A write for another tenant must not appear.

## Compare HTTP reads and direct streams

```sh
q=http://localhost:8080/runs/open
curl -i "$q"
curl -i "$q?waitForFirstResult=true&waitForFirstResultTimeout=2.5"
curl -i -X QUERY "$q" -H 'Content-Type: application/json' \
  -d '{"arguments":{},"paging":{"page":0,"pageSize":10},"sorting":{"field":"id","direction":"ascending"}}'
curl -NsS -H 'Accept: text/event-stream' "$q" | tee capture.sse
```

GET/QUERY: 200 means inspect `isReady`, `isSuccess` and `data` (ready nil may omit data); 202 means no allowed current result, including suppression. Wait controls stay in the URL even for QUERY. Use Boolean text and positive finite seconds; default wait 30s, capped by `MaximumWait`. Expiry returns 408; completion before an allowed first result fails. Enumerable-only sources require streaming (plain read: 400). HEAD tests admission without opening the source.

Direct SSE flushes headers even when pending; each complete `data:` event is a full QueryResult. Keep it open through the write. From the skill directory, `node scripts/check-frames.mjs < capture.sse` checks frames, not identity. For direct WebSocket, upgrade the **same query route** (e.g. `ws://localhost:8080/runs/open`); inspect `{"type":"Data","data":...}` text messages, not hub envelopes. Preserve proxy upgrade and flushing; embedded response wrappers must support the underlying writer operations.

Opening 401/403 is not an empty result. If the source emitted, check authorization, detached rendering, interception, then the guards installed with `builder.Queries().AddEmissionGuard`. For example, trace the verdict in the existing `Guard(ctx context.Context, c queries.EmissionContext) (queries.EmissionVerdict, error)` implementation: `queries.Allow` continues, `queries.Suppress` skips this candidate without satisfying a wait, `queries.DenyAndTerminate` ends delivery. `c.FirstDelivered()` is true **before** any successful delivery. Errors fail closed; log correlation and verdict, not arguments or credentials. Live direct denial sends a final unauthorized result before close.

## Follow the hub subscription

Upgrade `ws://localhost:8080/.cratis/queries/ws`. Wait for `Connected`; `payload` identifies this physical connection. `keepAliveIntervalMs` describes idle JSON `Ping`, not query traffic. WebSocket `Pong` echoes a Ping timestamp. Send these controls separately, with the write between them:

```json
{"type":"Subscribe","queryId":"open","revision":1,"payload":{"queryName":"Run.Open","arguments":{},"transferMode":"delta"}}
```

```json
{"type":"Unsubscribe","queryId":"open","revision":1}
```

On SSE, keep `GET /.cratis/queries/sse` open with `Accept: text/event-stream`. Use the same authenticated subject and tenant for each POST. For anonymous SSE preserve the GET's per-connection HttpOnly cookie in a session-aware client. After `Connected`, substitute its payload for `ID`:

```text
POST /.cratis/queries/sse/subscribe   (application/json)
{"connectionId":"ID","queryId":"open","revision":1,"request":{"queryName":"Run.Open","arguments":{},"transferMode":"delta"}}
POST /.cratis/queries/sse/unsubscribe   (application/json)
{"connectionId":"ID","queryId":"open","revision":1}
```

With `arc.ObservableOptions{SingleRequestSubscribe:true}` the GET may carry the first subscription as one base64url JSON `?subscribe=` value, so it does not depend on a second request reaching the same instance. An untrusted origin gets 403 before the value is read; the option off or a repeated parameter gets 400; an oversize value gets 414.

A 200 empty POST can be a no-op. Read `QueryResult.payload` on the open connection for the matching `queryId` and revision; `Unauthorized` or `Error` terminates that subscription, not siblings. Check malformed input (400), wrong/missing owner (404), oversize (413), capacity (429) or stopping host (503). Hub arguments are text/null; paging and sorting are flat `page`, `pageSize`, `sortBy`, `sortDirection`, not a QUERY body.

When `supportsSubscriptionRevisions` is true, replace with a higher positive safe integer; equal/newer unsubscribe retains a high-water mark. Try subscribe 1 after unsubscribe 2: no reactivation. Ignore in-flight obsolete results. Reconnect resets revisions and baselines; resubscribe under the current caller.

For eligible collections, `full` sends complete data; `delta` starts full then sends `changeSet` with `added`, `replaced`, `removed` items instead of data. Missing/unknown mode selects legacy: data plus change set, initially added-all. Compare stable JSON identities, not indices: reorder alone is not a change. Single items and collections without eligible identities stay full. Only successful local write/flush advances the baseline, not queue admission or client acknowledgement.

## Interpret limits and health

Inspect `arc.Options.Observable` (`arc.ObservableOptions`); zero fields select defaults. Diagnose the first exceeded limit rather than raising them together:

| Setting | Default and diagnostic use |
| --- | --- |
| `AllowedOrigins`, `AnonymousOwner` | Same-origin by default; add exact origins, not wildcards. Optional verified anonymous session evidence replaces cookie ownership, not authentication. Configure credentialed CORS separately. |
| `MaxObservations` | 1024 application observations, including opening or unjoined owners. |
| `MaxConnections`, `MaxConnectionsPerOwner` | 256 hub connections total, 8 per owner. |
| `MaxSubscriptions`, `MaxQueryIDs` | 64 outstanding operations and 1024 retained IDs per connection; IDs are not evicted. |
| `MaxOpenings`, `MaxOpeningsPerConnection` | 32 concurrent openings globally, 4 per connection. |
| `MaxOutboundJobs`, `MaxQueuedBytes`, `MaxStreamingBytes` | 64 pending/in-flight jobs and 32 MiB per connection, 256 MiB retained globally. Exhaustion closes a slow connection rather than dropping deltas. |
| `MaximumWait`, `WriteTimeout`, `CloseGrace` | 5 min first-result ceiling, 10s per stream write/flush, 5s initial cleanup. An unjoined owner continues to count; retry Shutdown to join. |
| `KeepAliveInterval`, `ConnectionLifetime` | 30s idle hub ping, 12h connection lifetime. Compare with proxy deadlines. |

Also inspect `Options.HTTP.MaxBodyBytes` (default 1 MiB) for inbound controls and `MaxResponseBytes` (16 MiB) for encoded frames and baselines.

Health is off unless configured, e.g. `arc.Options{QueryHealth: &arc.QueryHealthOptions{Roles: []string{"Operations"}}}` at builder creation. Authenticate with a matching role; compare `GET /.cratis/queries/health` before subscribe, after opening and after cancellation. `observations` groups application owners; `hubs` counts physical connections; `openings` and `operations` distinguish admission from outstanding work including retired-but-unjoined subscriptions. Counts overlap and are not a globally atomic sample.

## Not supported in this SDK

- Per-caller subscription IDs, arguments and cached rows in query health — correlate your own connection frames instead.
- Direct-route deltas, periodic direct SSE pings or replay by SSE event ID — use a hub for deltas/keep-alive; reconnect with a fresh baseline.
- SSE Pong control or credential refresh inside a WebSocket subscription — observe hub Ping on SSE; open a new authenticated connection after scope changes.

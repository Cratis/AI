# C#: trace a missing delivery run on one subscription

Use the application's ASP.NET Core Arc host (`builder.AddCratisArc()`); for sockets put `app.UseWebSockets()` before `app.UseCratisArc()`. Use the generated proxy's actual route and `queryName`, not a name inferred from the URL. Names below are illustrative. Use a test caller, authorized tenant and non-sensitive data; keep real credentials out of transcripts.

## Establish the baseline

Set `route` to the absolute query URL without query parameters. Configure curl with the same credentials and tenant selection as the caller. A snapshot and a subscription are different requests:

```sh
curl -i "$route?depot=North"
curl -i "$route?depot=North&waitForFirstResult=true&waitForFirstResultTimeout=10"
curl -sS -N -H 'Accept: text/event-stream' "$route?depot=North" | tee capture.sse
```

For a subject, the first GET reads its current `Value` if available (e.g. `BehaviorSubject<T>`); a ready, successful empty list is a baseline. Without a readable value (including MongoDB `Observe()`), expect 202, not an empty list. A suppressed current value can also give 202. Waiting subscribes for the first allowed value (positive timeout in seconds, default 30); 408 means none before timeout, 403 means terminal denial, and source failure or completion before a value can give 500. Repeated waits start new executions; they cannot prove a later emission on the original subscription. A plain HTTP read of a model-bound query returning `IAsyncEnumerable<T>` gives 400 with only a `message` body (it requires a streaming connection), not a QueryResult: this is not an argument or validation failure, so probe it with `Accept: text/event-stream` or a WebSocket. A controller action returning `IAsyncEnumerable<T>` instead collects allowed items until completion and answers with the bare array on success; the subject wait timeout does not bound that enumeration.

The transport is chosen per request: a WebSocket upgrade wins, otherwise an `Accept` header containing `text/event-stream` selects SSE, otherwise it is a plain HTTP read.

To reproduce a generated query's structured read, match the failing request, including its zero-based page and sort. `GeneratedApis.EnableQueryHttpMethod` is on by default; when disabled, use GET.

```sh
curl -i -X QUERY "$route" -H 'Content-Type: application/json' \
  -d '{"arguments":{"depot":"North"},"paging":{"page":0,"pageSize":20},"sorting":{"field":"departure","direction":"asc"}}'
```

## Find the first missing identity

1. Keep direct SSE open after the first ready result. Submit a matching delivery run through the normal command path; check command success and retain its ID. Ensure its sort position falls on the observed page.
2. Check the **reader's** resolved tenant database and collection. For example in `mongosh`, use `db.deliveryRuns.findOne({_id: runId})` with the actual BSON identity. If absent, trace persistence or projection catch-up before debugging HTTP.
3. If present, start `db.deliveryRuns.watch().next()` on that collection **before** a fresh write. Match `documentKey._id`; change streams require a replica set or sharded cluster. Separately observe the server source for the same arguments. A matching change but no updated source value points to the watcher, the predicate or a one-time materialization instead of `collection.Observe(...)`. A date boundary alone does not cause a database notification.
4. If the source emits, check caller restrictions and `IGuardObservableQueryEmission.Guard(context)`: `Allow` delivers, `Suppress` skips this candidate, `DenyAndTerminate` ends delivery; a throwing guard fails closed. Distinguish this from a query rejected at opening (arguments, authentication or authorization). Record correlation ID and outcome, not credentials. After an identity/tenant change, establish a fresh subscription.
5. Inspect whole SSE `data:` events, not individual chunks. From the skill directory run `node scripts/check-frames.mjs < capture.sse` after stopping capture. It skips not-ready events and requires two successful frames; independently confirm the second contains the test ID. If direct SSE works, follow the actual hub frames before changing the source. For a direct socket comparison, open the same query URL and arguments with `wss:` (or `ws:` for HTTP) using a WebSocket client with the same scope; verify both upgrade and a later result.

## Compare the hub subscription

Open `/.cratis/queries/ws` by WebSocket. `Connected.payload` is the physical connection ID, **not** a subscription. For a revision-capable connection (`supportsSubscriptionRevisions`), a pair of client controls looks like this; replace `queryName` with the exact proxy identifier:

```json
{"type":"Subscribe","queryId":"trace","revision":1,"payload":{"queryName":"DeliveryRuns.Open","arguments":{"depot":"North"},"page":0,"pageSize":20,"sortBy":"departure","sortDirection":"asc","transferMode":"delta"}}
```

Inspect `QueryResult.payload` on `trace` and revision 1. `Error` or `Unauthorized` is not an empty successful result. When finished send `{"type":"Unsubscribe","queryId":"trace","revision":2}`. A delayed revision 1 subscribe must not reopen `trace`; compare connection as well as query ID and revision after reconnecting.

For SSE hub, keep `GET /.cratis/queries/sse` open. Use the same owner credentials for both controls. Example POST bodies (`application/json`), substituting `Connected.payload` for `issued-id`:

- `/.cratis/queries/sse/subscribe`: `{"connectionId":"issued-id","queryId":"trace","revision":1,"request":{"queryName":"DeliveryRuns.Open","arguments":{"depot":"North"}}}`. Read results on the **open stream**, not the POST response.
- `/.cratis/queries/sse/unsubscribe`: `{"connectionId":"issued-id","queryId":"trace","revision":2}`. Siblings remain subscribed. Invalid control fields can give 400; a missing or unowned connection gives 404.

On hub subject collections, `full` sends snapshots only; omitted mode sends snapshots plus change sets when identity supports them. `delta` starts with a full baseline, then can send only `changeSet`. Look for a stable case-insensitive `Id` property; without identity the server sends data instead. An ordered delta that would not reproduce the new order also falls back to a snapshot. Replace state on a snapshot; don't apply patches against a previous connection's baseline. Async enumerable streams do not use `transferMode`.

## Distinguish idle, overload and access failures

Check these host settings under `Cratis:Arc` against what actually happened:

- `Query:KeepAliveInterval` defaults to 30 seconds; zero or negative disables it. Compare `Connected.keepAliveIntervalMs`, idle `Ping` frames and proxy timeouts. Ordinary traffic postpones idle pings; ping is not a result.
- `Query:AllowedWebSocketOrigins`: unset allows all; an empty array allows only same-origin browsers; listed origins extend same-origin, and `*` allows any. Clients without `Origin` pass this check: command-line success doesn't establish browser access. Origin admission is not authorization.
  - Once the setting exists, a WebSocket connection is accepted when it has no `Origin`, when its `Origin` equals the request's own scheme, host and port (from the `Host` header and the connection scheme as ASP.NET Core sees them), or when its `Origin` is listed. Anything else gets 403 on the upgrade, before any query runs, and a Warning log `Refused WebSocket connection to {path} from origin '...'`.
  - Behind a proxy that terminates TLS or rewrites `Host`, apply ASP.NET Core forwarded headers from the trusted proxy, or list the public origin.
  - Loopback gets no exception: a dev server on another port, or a dev proxy that rewrites `Host` (Vite `changeOrigin: true`), needs its origin listed in Development-only configuration.
  - CORS does not govern WebSocket connections.
  - To verify, expect `101 Switching Protocols` on `/.cratis/queries/ws` from each intended origin, and 403 plus that warning from an unlisted one.
- `Query:MaxQueuedEmissionsPerSubscription` defaults to 256 (minimum 1), including the in-flight emission. Overflow terminates that hub subscription or closes a direct connection. Compare source rate to consumer throughput before increasing it; reconnect for a fresh baseline.
- `QueryHealth:RequireAuthentication` defaults to authenticated outside Development and anonymous access in Development. `QueryHealth:Roles`, e.g. `"Operations,Support"`, requires authentication and any one configured role. Restrict the feed: it shows other subscriptions, not just the requesting caller's.

As a permitted operator, `curl -sS "$origin/.cratis/queries/health"` before and after subscribing/cancelling. `Cratis.Arc.Queries.QueryHealth.ObserveHealth` exposes `connections`, `totalConnections`, `totalSubscriptions` and `querySubscriptions` grouped by query identifier. Match the subscriber, protocol and `lastDataServedAt`; counts alone do not prove the row arrived.

**Not supported in this SDK:** `QueryOptions` has no per-owner connection quota, maximum inbound frame size or handshake timeout setting. Inspect the ASP.NET Core host and proxy limits instead. There is no plain HTTP snapshot of a model-bound async enumerable (400) and no subject-style bounded first-result wait for any async enumerable; open SSE or a WebSocket and cancel the probe explicitly.

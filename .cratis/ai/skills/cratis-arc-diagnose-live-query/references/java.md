# Trace a Java observable query on Spring Boot

## Prove the source and direct route

Use the running Arc Spring host, its generated observable performer and the affected caller's credentials and tenant. Names below are illustrative. A static query on a `@ReadModel` can return a JDK `Flow.Publisher`; a plain `List` is a one-shot read. For example, a single-process state source inside `DeliveryRun` could be:

```java
private static final ObservableState<List<DeliveryRun>> runs = new ObservableState<>(List.of());
public static Flow.Publisher<List<DeliveryRun>> active() { return runs; }
```

`io.cratis.arc.queries.ObservableState` has a readable current value (`runs.get()`). After a matching write the producer must publish the new snapshot (`runs.set(List.copyOf(activeRuns))`). A new subscriber gets the current snapshot; a slow one can skip intermediate values. State in one JVM does not notify another. For an ordinary `java.util.concurrent.Flow.Publisher`, attach a test subscriber before writing, request demand in `onSubscribe`, compare `onNext` values and cancel afterwards. A `SubmissionPublisher` does not replay the last item. For an existing RxJava 3 source verify `io.cratis:arc-rxjava3` is present (it is not published to Maven Central, so it comes from a source build); producer overflow of the 64-value adapter buffer fails the stream rather than silently dropping rows.

Use the actual generated query URL as `$route` (no query string in this example). Keep the same scope on every probe:

```sh
curl -i "$route"
curl -i "$route?waitForFirstResult=true&waitForFirstResultTimeout=5"
curl -i -X QUERY "$route" -H 'Content-Type: application/json' \
  -d '{"arguments":{},"paging":{"page":0,"pageSize":25},"sorting":{"field":"id","direction":"ascending"}}'
curl -NsS -H 'Accept: text/event-stream' "$route" | tee capture.sse
```

A ready empty snapshot is not a pending result. A publisher without a readable current value normally gives `202` (`isReady=false`); the bounded wait tests for a first allowed emission, not later delivery, and gives `408` with an error QueryResult when none arrives in time. QUERY is a snapshot, enabled by default (`cratis.arc.endpoints.enable-query-http-method`); if disabled, use GET. Match the client's actual paging and sort on every comparison. With direct SSE open, issue one matching write and find its identity in a second successful `data:` result. From the skill directory run `node scripts/check-frames.mjs < capture.sse` on the saved direct stream; two frames alone don't prove the right row arrived.

For a direct WebSocket upgrade, use the same query path with `ws:`/`wss:`. Look for `{"type":"Data","data":...}` after the handshake. Both direct and hub sockets need Spring WebSocket on the application classpath (e.g. `org.springframework.boot:spring-boot-starter-websocket`) and an upgrade-capable proxy. SSE needs neither upgrade nor that dependency.

## Follow one logical hub subscription

On `/.cratis/queries/ws`, `Connected.payload` is the physical connection ID, not a subscription. Send these controls separately, leaving the subscription open through the write. Substitute the generated fully qualified query name, not the URL:

```json
{"type":"Subscribe","queryId":"probe","revision":1,"payload":{"queryName":"Dispatch.DeliveryRun.Active","arguments":{},"transferMode":"full"}}
```

```json
{"type":"Unsubscribe","queryId":"probe","revision":2}
```

Match `QueryResult`, `Unauthorized` or `Error` by `queryId` and `revision`. When `supportsSubscriptionRevisions` is advertised use increasing positive safe integers for each ID; replaying revision 1 after revision 2 does not reopen it while the host keeps the cancellation record (up to two minutes and 1024 cancelled IDs per connection); after that, it can. `Ping`/`Pong` carry timestamps, not data; compare idle traffic to `Connected.keepAliveIntervalMs`.

For the SSE hub keep GET `/.cratis/queries/sse` open. POST JSON to its `/subscribe` control, e.g. `{"connectionId":"<Connected.payload>","queryId":"probe","revision":1,"request":{"queryName":"Dispatch.DeliveryRun.Active"}}`. POST `{"connectionId":"<Connected.payload>","queryId":"probe","revision":2}` to `/unsubscribe`. Use the connection owner's credentials. For both hubs the subscription request takes string argument values and optional `page`, `pageSize`, `sortBy`, `sortDirection` (not the QUERY-body shape).

Start with `full` to compare complete snapshots. With `delta`, check the full baseline then later `changeSet`s. Omitted or unrecognized mode sends full snapshots plus change sets (initially all added). Missing, null or duplicate keys in explicit delta mode fall back to serialized JSON set membership: edits can become remove/add; duplicate counts and order changes cannot be reconstructed. Use full delivery for order-sensitive views.

## Distinguish denial, suppression and overload

An anonymous hub connection can open while a protected subscription fails. Check the captured principal, tenant, validation and correlation ID, then the rendered page. In an existing `GuardObservableQueryEmission` bean, inspect `guard(ObservableQueryEmissionContext context)` and its `CompletionStage<ObservableQueryEmissionVerdict>`: `ALLOW` permits delivery, `SUPPRESS` skips this candidate, `DENY_AND_TERMINATE` ends the subscription. A blocking bean can implement `BlockingObservableQueryEmissionGuard.guardBlocking`. Inspect `context.isFirstEmission()`, `context.getTenantId()` and the policy decision without logging row data. The most restrictive decision wins; guard failures deny. Source completion, cancellation and errors are different from suppression.

Inspect Spring settings under `cratis.arc.observable-queries.` before changing them:

| Property | Default | What to compare |
|---|---|---|
| `web-socket-enabled` | true | False removes socket routes; try direct SSE. |
| `allowed-origins` | empty | Compare the browser's Origin to the host; allow only an intended cross-origin frontend. |
| `wait-for-first-result-timeout` | 30s | Upper bound on the requested wait, not a streaming timeout. |
| `keep-alive-interval` | 30s | Compare heartbeat interval to intermediary idle timeouts. |
| `connection-timeout` | 30m | Compare connection lifetime with disconnect time. |
| `maximum-connections` | 1000 | Compare physical connection load at opening. |
| `maximum-subscriptions-per-connection` | 100 | Count logical subscriptions on that connection. |
| `outbound-buffer-capacity` | 64 | Look for a slow/draining consumer before raising capacity. |
| `maximum-inbound-message-size` | 65536 bytes | Compare inbound control size, not result row count. |
| `overload-retry-after-seconds` | 5 | `Retry-After` on rejected WebSocket upgrades only; SSE and hub overload use `cratis.arc.overload-retry-after-seconds`. |

Compare GET or QUERY `/.cratis/queries/health` before subscribe, during delivery and after cancel. `QueryHealth.getConnections()` and `getQuerySubscriptions()` expose connection and grouped subscription views; tracking an ID proves admission, not delivery. Both methods require authentication when authentication handlers are registered; restrict access since caller and connection metadata are sensitive. Use Actuator rather than query health for liveness.

## Not supported in this SDK

- Reactor `Flux` and `org.reactivestreams.Publisher` as generated observable return types — expose a JDK `Flow.Publisher` instead.
- Synchronous current-value reads from an arbitrary JDK publisher — use a bounded first-result wait or keep the subscription open; use `ObservableState` if the producer owns replayable state.
- Positional changes in collection delta frames — request `full` rather than inferring list order.

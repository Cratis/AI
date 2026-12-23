# Connect and register a Go workload

From the application's Go module run `go get github.com/cratis/chronicle.go`. Use a compatible Go toolchain and a reachable kernel. Import the module as `chronicle` and its subpackages by their final path component (`events`, `eventsequences`, etc.). Names below are illustrative.

## Start and stop one client

Prepare a registry at startup. Obtain `uri` (including production credentials) from secret configuration; reject a missing value. Supply a bounded startup context and an already authorized namespace. Return the client to the process owner only after registration succeeds:

```go
type GateOpened struct { Lane string `json:"lane"` }

func open(ctx context.Context, uri string, ns chronicle.Namespace) (*chronicle.Client, *chronicle.EventStore, error) {
    r := chronicle.NewRegistry()
    if _, err := chronicle.RegisterEvent[GateOpened](r, events.WithID("gate-opened")); err != nil {
        return nil, nil, err
    }
    c, err := chronicle.Dial(ctx, chronicle.WithConnectionString(uri), chronicle.WithRegistry(r))
    if err != nil { return nil, nil, err }
    s, err := c.EventStore(ctx, "yard", chronicle.WithNamespace(ns))
    if err != nil { return nil, nil, errors.Join(err, c.Close()) }
    return c, s, nil
}
```

`NewClient(opts...)` or `NewClientContext(ctx, opts...)` prepares without connecting; call `c.Connect(ctx)` when ready. For separate host configuration and activation phases, `p, err := chronicle.CaptureClient(opts...)`, then `c, err := p.Prepare(ctx, scopes)`; check each error. Prepare once; retry failed preparation with a fresh capture. `WithServices(scopes)` supplies a borrowed `reactors.ScopeFactory`; do not also pass explicit scopes to `Prepare`.

`EventStore` ensures the store/namespace and waits for required registration before returning its cached handle. Omitting `WithNamespace` selects `Default`; selection is not authorization. Handles are concurrency-safe. `s.Name()` and `s.Namespace()` identify their coordinates. `out, err := s.WaitForRegistration(ctx)` waits for this namespace's current generation; cancellation stops the waiter, not the shared pass. Inspect `out.IsSuccess()`, `Generation`, `Pass`, `Attempts`, `Artifacts`, `Failure`, `RetryPending`; a zero outcome is not success. Use `errors.As` with `*chronicle.RegistrationError` for partial progress and `errors.Is(err, context.DeadlineExceeded)` for timeout. `c.Ready(ctx)` covers handles cached at call time, not future stores or observer catch-up.

For a wiring test only, in a disposable namespace call `res, err := s.EventLog().Append(ctx, freshSource, GateOpened{Lane:"north"})`; check `err` then `res.Err()`. Reconcile an ambiguous plain append before retrying. If the write must be safe to retry, use `AppendOnce(ctx, key, source, event, options...)` from the first attempt on a kernel that supports it; retry with the same key and unchanged inputs. Read `items, err := s.EventLog().ReadSource(ctx, freshSource, eventsequences.SourceFilter{})`; expect one matching event there and none with the same query on a second empty namespace handle. Check both read errors before comparing.

- `names, err := c.EventStores(ctx)` lists authorized stores; `partitions, err := s.Namespaces().List(ctx)` lists namespaces in this store.
- `s.Namespaces().Ensure(ctx, ns)` idempotently creates. `s.Namespaces().Remove(ctx, ns)` irreversibly deletes the explicit target, not necessarily this handle's namespace. Stop **all** clients using it first. Missing target is a no-op; default namespace and system store are protected. Inspect server state after uncertain failure; handles are not invalidated.
- `err := c.EvictEventStores()` clears lookup and future automatic registration membership without I/O. Old handles and watches remain live; the next lookup uses a new facade. Not a resource cleanup operation.
- Stop admitting work, then `err := c.Shutdown(shutdownCtx)` to drain admitted calls and close. It drains only RPCs already admitted: application work that has not yet entered an RPC is refused before dispatch with `ErrClosed`, so finish or hand back in-flight application work before calling it. `c.CloseContext(ctx)` cancels immediately with a bounded wait; `c.Close()` cancels and joins without a deadline. A deadline leaves cleanup in progress; join again. Close borrowed resources afterwards.

## Endpoint, security and supervision options

Below, `With…` options are in `chronicle` and are passed to `Dial` or `NewClient`. Never log raw URIs. `chronicle.ParseConnectionString(uri)` validates syntax without I/O; unknown and duplicate keys fail. Percent-encode reserved credential characters, or attach raw values from your secret store to the parsed endpoint with `WithCredentials(clientID, secret)` or `WithAPIKey(key)`; each returns a copy and an error. Pass the copy's `StringWithCredentials()` to `WithConnectionString` and never log it; `String()` omits credentials.

- `WithConnectionString("chronicle://one:35000,two:35000")` uses direct endpoints. Default is `chronicle://localhost:35000`; omitted TLS credentials use the public development OAuth client, not anonymous auth. For a matching local self-signed kernel only, `WithDevelopmentDefaults()` permits its certificate.
- `chronicle+srv://cluster.example` re-resolves `_chronicle._tcp.cluster.example` each generation. Trust DNS: the target receives credentials. At most 64 candidates. `?srvNameServer=127.0.0.1:53` selects DNS or `WithSRVResolver(resolver)` supplies a cancelable resolver.
- Default `least-connections` probes endpoint counts and reserves best effort. `?loadBalancer=round-robin` or `random` selects per generation. `WithLoadBalancer(strategy)` calls `Next(ctx, candidates)` each attempt; return an offered address, respect cancellation. Do not combine with a URI balancer or borrowed channel.
- Use OAuth userinfo (`client-id:encoded-secret@host`), `?apiKey=encoded-key` for `api-key` RPC metadata, or `WithTokenSource(source)` for a concurrent, cancelable external bearer source. The source stays caller-owned: the client never closes it, so close it after the client. Its `Token(ctx)` must return when `ctx` is cancelled; the client cannot stop a callback, so one that ignores cancellation makes `Close()` wait forever (`CloseContext(ctx)` bounds the wait, not the callback). The same holds for a `WithSRVResolver` resolver. `WithNoAuthentication()` or `?auth=none` suppresses SDK authentication. Do not combine authentication modes.
- For an external OpenID Connect authority, pass `WithAuthority(authority, scopes...)`, which discovers the token endpoint, or `WithTokenEndpoint(endpoint, scopes...)`. The connection string's userinfo supplies the client ID and secret registered there; the development pair is refused, and so is `disableTls=true`. Tokens need the kernel's audience (`chronicle` by default) and a subject, and the kernel must trust the same authority. These requests use HTTPS and the system trust store only: `WithTLS`, URI certificate options and `WithDevelopmentDefaults()` do not apply to them. Use `WithTokenSource` when the provider needs HTTP Basic, an assertion, an `audience` parameter or a custom trust store.
- TLS verifies by default. `?caCertificatePath=/run/ca.pem` replaces system roots; `certificatePath=/run/client.pem` adds a leaf-first client chain and unencrypted private key for mutual TLS. Or `WithTLS(&tls.Config{RootCAs: roots, Certificates: certs})`; do not mix with URI certificate files. `skipTlsValidation=true` disables verification, not encryption; `false` overrides development defaults. `disableTls=true` uses plaintext even for OAuth and probes: use only on an independently secured hop, never with `WithTLS` or a client certificate.
- `WithGRPCConnection(conn)` borrows an owner-secured channel. Explicitly select an OAuth authority URI, token source or `WithNoAuthentication()` (e.g. owner handles auth); owner controls routing and must disable ambiguous write retries. Client shutdown does not close the channel.
- `WithConnectTimeout(8*time.Second)` changes the positive connection budget (default 5s); bound registration separately with its context. `WithSkipCompatibilityCheck()` or `skipCompatibilityCheck=true` skips structural negotiation at caller risk, not authentication. A rejected negotiation returns `*chronicle.CompatibilityError` (`ServerVersion`, `Details`): match it with `errors.As` and align the releases.
- `WithKeepAliveTimeout(12*time.Second)` changes the logical heartbeat silence limit (5s). Transient loss reconnects and replays registration; authentication rejection or incompatibility requires explicit `Connect` after correction.
- For a short-lived producer, `WithSkipKeepAlive()` or `skipKeepAlive=true` substitutes a protected startup probe for the logical session; HTTP/2 pings remain. No guaranteed replay on kernel restart; incompatible with heartbeat timeout, reactors, read-model reactors and even passive reducers.
- `WithRegistrationMode(mode)` sets what every store handle registers; `WithStoreRegistrationMode(mode)` overrides it for one `EventStore` call. `RegistrationInline` (default) registers everything. `RegistrationEventTypesOnly` sends the store, namespace and the registry's whole event type catalog, for a store another application owns and has agreed to share. `RegistrationAtDeployment` sends nothing: a deployment job must first open an Inline handle with the same definitions, and the SDK does not check that it did. The two restricted modes run no reactors or reducers, send no seeds and refuse later `Register…` calls with `ErrUnsupported`. A mode is not an authorization boundary.
- `WithRegistrationRetry(chronicle.RegistrationRetry{MaxAttempts:3, InitialDelay:time.Second, MaximumDelay:10*time.Second, AttemptTimeout:8*time.Second})` replaces the entire idempotent-stage policy (defaults 5, 2s, 30s, 30s). One worker retries transient exhaustion after maximum delay; don't loop on invalid definitions.
- Session-free reads by key, `GetAll` collection reads and one-shot materialized windows are retried on gRPC `Unavailable`: up to five attempts, waiting at most 10 seconds in total between them and never past the context's deadline. An unreachable kernel therefore fails such a read later than before. Session reads, streams, appends and other writes are not retried. Do not add your own retry around a read; a retry policy on a channel passed to `WithGRPCConnection` adds attempts to these.
- `WithMaxSendMessageSize(8<<20)` and `WithMaxReceiveMessageSize(16<<20)` set independent byte limits (1 through 2147483647). Owned channels default to 100 MiB each; borrowed channels retain owner limits absent an override.

## Artifacts, context and diagnostics

- `WithRegistryForStore("yard", r)` replaces the default `WithRegistry` snapshot for that store, not one namespace. `a, err := c.Artifacts("yard")` inspects prepared artifacts; `ec, rc, err := c.Catalogs("yard")` accesses event and read-model catalogs.
- `WithEventTypeGenerationValidation(true)` opts into kernel schema checks and requires complete adjacent migrations above generation one. Give artifacts stable explicit IDs.
- For generation-specific delivery use `reactors.WithGenerationDelivery(events.Pinned)` or `reducers.WithGenerationDelivery(events.Pinned)` on the declaration. Default `events.Compatibility` selects from generational content with content fallback.
- `WithDefaultSinkType(readmodels.SQL)` changes the MongoDB model default; `readmodels.InMemory` and `readmodels.NoSink` are alternatives. `WithDefaultGraphSinkType(graphs.InMemoryGraph)` changes the separate Neo4j default. Explicit artifact sinks win; neither provisions a backend.
- `WithNamingPolicy(serialization.CamelCase)` changes field naming across artifacts; default preserves Go spelling, explicit JSON tags win. `serialization.LegacyGoCamelCase` is for contracts using that spelling.
- `WithDefaultConcurrencyStrategy(strategy)` replaces automatic optimistic scope selection; explicit scopes bypass it. `WithCheckFirstAppendIntoAScope(true)` protects competing first writes in empty resolved scopes, not explicit unchecked appends.
- `WithIdentityProvider(actor)`, `WithCorrelationProvider(correlation)` and `WithCausationProvider(chain)` supply actor, correlation and full causation from application context. Handled provider values override context; explicit append correlation bypasses the provider. `WithRootCausation(metadata.RootCausation{ProgramIdentifier:"yard-worker", SoftwareVersion:build, SoftwareCommit:revision})` captures root attribution once; existing upstream roots win. Machine name and process ID are separate opt-ins.
- `WithEventEnrichers(first, second)` runs borrowed enrichers in order. `WithAppendOriginResolver(resolve)` selects local immediate-append attribution; unit commits bypass it. Providers must support concurrent synchronous calls.
- `WithLogger(logger)` borrows a `*slog.Logger` instead of the captured `slog.Default()`. `WithGRPCStatsHandler(handler)` instruments every owned generation, not a borrowed channel; owner flushes exporters. `WithOnConnected(onUp)` and `WithOnDisconnected(onDown)` receive `func(context.Context, chronicle.ConnectionEvent)` notifications, not registration receipts. Never gate readiness, start-up or health on a hook: Connected means the protocol session is ready, not that artifacts are registered or observers attached, and a hook can be skipped. When a connection ends before its Connected hooks start, both its Connected and Disconnected notifications are dropped, so a counter or flag driven by hooks can miss a connection. Every delivered Connected does get exactly one Disconnected. Hooks run on the client's own dispatcher, never on the caller's goroutine. Connecting, reconnecting, RPCs and `Ready` do not wait for them. Two things do: the dispatcher runs one notification's hooks concurrently and waits for all of them before it delivers the next notification, so a slow hook delays every later one; and `Close` and `Shutdown` wait for running hooks to return (`CloseContext(ctx)` bounds that wait). Never call `Close` or `Shutdown` from a hook: it waits for the hook it is running in. Signal another goroutine to close the client instead, and keep hooks short. Wait on `c.Ready(ctx)` or a store handle's `s.WaitForRegistration(ctx)` instead.

## Errors to react to

Match sentinels with `errors.Is` and typed errors with `errors.As`; all are in package `chronicle`. gRPC status codes stay inspectable with `status.Code(err)`.

| Error | Meaning | Do |
| --- | --- | --- |
| `ErrInvalidConfiguration` | An option, URI, ID or declaration is invalid | Fix the code or configuration; never retry |
| `ErrNotRegistered` | The event type is not in the client's registry | Register it before `Dial`/`NewClient` |
| `ErrUnsupported` | This SDK or the connected kernel lacks the capability | Use the documented alternative; do not work around it |
| `ErrClosed` | The client was closed. Returned bare from a write, it was refused before dispatch: nothing was sent | Stop; create a new client only at process level. Hand the unsent work back to its source; do not reconcile it as an unknown write |
| `ErrNotPrepared`, `ErrPreparationInProgress`, `*ClientStateError` | A captured client was used before or during `Prepare` | Finish preparation first |
| `ErrSessionLost` | The kernel no longer knew this connection; the client reconnects by itself | Nothing; seen as the `Err` of a disconnect notification |
| `ErrProtocol` | The kernel reply was missing or inconsistent | Treat a write's outcome as unknown; check client and kernel releases |
| `*AuthenticationError` | The credentials were rejected (`StatusCode`) | Correct the credentials, then `Connect` again |
| `*CompatibilityError` | Client and kernel contracts differ | Align the releases |
| `*LoadBalancerError` | A custom load balancer failed or returned an unknown address | Fix the strategy |
| `*RegistrationError` | A registration pass failed; `Outcome` holds the detail | Fix the named artifact, or wait again when `RetryPending` |
| `*EnvelopeError` | The kernel answered but refused: `Authorized`, `AuthorizationFailureReason`, `ValidationResults`, `ExceptionMessages` | Fix the request or permission; keep the messages out of user-facing output |
| `ErrDestructiveRegistrationUnknown` | A runtime projection registration, or the replay a late `RegisterReactor` or `RegisterReducer` runs, had an unknown outcome; the store refuses further runtime definitions | Add no more projections, reactors or reducers at run time on this client; reads, appends and startup registration keep working. Declare the projection in the startup registry instead |

A connect or disconnect notification receives a `chronicle.ConnectionEvent`: `Generation`, `ConnectionID`, `Address` and `Err` (nil on connect, the cause on disconnect, `ErrClosed` on shutdown). A custom token source implements `Token(ctx) (chronicle.Token, error)`, returning `Token{AccessToken, Expiry}`.

## Other store services

`store.Patterns()` queries behavior the kernel has mined from recorded events; read [behavior patterns](go-patterns.md) only when asked for that.

## Not supported in this SDK

- Implicit request namespace or automatic middleware: authenticate and authorize in application middleware, propagate context and select the namespace explicitly.
- Automatic artifact scanning or a default-ID drift policy: build the intended explicit registry, use stable IDs and check registration. No general serverless preset: use the short-lived producer option only within its exclusions.
- Password-protected certificate URI (`certificatePassword`): load keys securely into `WithTLS` instead.
- Client-wide delivery, observation multiplexing or partition-concurrency switches: use declaration-level generation selection and capacity-plan observer workloads separately.
- Global unit-of-work lifecycle or reactor result/error pipeline switches: own transaction boundaries and handle outcomes in the application; `reactors.WithReadModelErrorHandler(handler)` is specific to read-model reactors.
- A general program/build identity option for the session: use root causation for occurrence attribution and deployment logging for operations.

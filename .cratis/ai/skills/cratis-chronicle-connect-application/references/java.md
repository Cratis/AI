# Connect a Java application

## Contents

- Own one client
- What fails at startup
- Endpoints, credentials and trust
- Workload options
- Spring Boot ownership
- Startup errors and tracing
- Not supported in this SDK

## Own one client

Use `io.cratis:chronicle` from Maven Central and a gRPC transport such as `io.grpc:grpc-netty-shaded` on the runtime classpath. Use the blocking facade on a worker thread, not an event loop. Names below are illustrative.

Supply `CHRONICLE_URI` through your deployment's secret configuration. It should include the deployment credentials and `skipTlsValidation=false`. Put the compiled artifacts on the application's runtime classpath. For example, in package `dispatch.events`, declare `@io.cratis.chronicle.events.EventType public record GateOpened(String gate) {}`.

```java
import dispatch.events.GateOpened;
import io.cratis.chronicle.ChronicleOptions;
import io.cratis.chronicle.java.BlockingChronicleClient;
import java.util.UUID;

// Inside the workload entry point:
var options = ChronicleOptions.fromConnectionString(System.getenv("CHRONICLE_URI"))
    .withArtifactsFrom("dispatch.events");
try (var client = BlockingChronicleClient.connect(options)) {
    var store = client.getEventStore("Dispatch", "wiring-test");
    store.awaitRegistration();
    // Disposable wiring test only, not a readiness probe:
    var source = UUID.randomUUID().toString();
    var log = store.getEventLog();
    var result = log.append(source, new GateOpened("west"));
    if (!result.isSuccess() || log.getFromSequenceNumber(result.getSequenceNumberValue(), source).isEmpty())
        throw new IllegalStateException("Append or read failed");
    var other = client.getEventStore("Dispatch", "wiring-control");
    if (other.getEventLog().hasEventsFor(source)) throw new IllegalStateException("Wrong namespace");
}
```

Hold the client until all work finishes; `close()` calls `dispose()`. `getEventStore("Dispatch")` uses `Default`, not a request tenant. Handles reuse an underlying store by name/namespace. `client.getEventStores()` reads a snapshot of store names; `client.evictEventStores()` clears the local cache for future lookups, not kernel data. `awaitRegistration()` blocks for the automatic registration pass or throws on terminal connection failure; return means a first pass was attempted, even if artifact registration threw. Inspect registration diagnostics; this is neither proof that every definition succeeded nor observer catch-up. With `options.withoutAutoRegistration()` it returns immediately: call `store.registerAll()` yourself if this process owns registration.

## What fails at startup

With default connection options, `BlockingChronicleClient.connect` dials the kernel and runs the compatibility preflight before it returns, so it can fail before returning the client; there is no lazy connect. With `skipCompatibilityCheck=true`, do not rely on `connect` to detect an unreachable or incompatible kernel. With `skipKeepAlive=true`, a dial failure is recorded in the connection lifecycle instead of thrown by `connect`; it surfaces as `ChronicleConnectionFailed` from `awaitRegistration()` or the first append. The `connect` rows below describe the default options. Credentials are **not** checked in `connect` under any options: a failed token request is only written to standard error and the client is still returned.

| Call | Failure | React |
| --- | --- | --- |
| `connect` | Nothing listening, wrong host or port, or an untrusted certificate with `skipTlsValidation=false`: `io.grpc.StatusException` with status `UNAVAILABLE`. No operation was sent | Fail startup and let the supervisor restart the process, or retry `connect` with backoff |
| `connect` | The kernel rejects the client's contracts: `io.cratis.chronicle.connection.ChronicleServerIncompatible`, an `IllegalStateException`. No operation was sent | Never retry; align the client and kernel releases |
| `connect` | A connection string with `apiKey`: `IllegalArgumentException` | Fix the configuration |
| `awaitRegistration()` or the first append | The kernel refuses the connection: `io.cratis.chronicle.connection.ChronicleConnectionFailed`, a `RuntimeException` whose message names the status (`UNAUTHENTICATED` for a wrong client ID or secret, `PERMISSION_DENIED` for a client that is not permitted) | Report not ready. If the configured client ID or secret is wrong, correct it and restart the application: the background retry reuses the connection string the client was built with. If only the kernel side needs correction (the client's registration or its permissions), keep the client and add no retry loop: its background retry recovers and later calls succeed once the kernel accepts it |
| `awaitRegistration()` or the first append | The kernel became unreachable after `connect`: nothing is thrown and the call waits with no limit of its own | Bound the startup wait as below |

`StatusException` is a checked exception that `connect` does not declare, so `catch (StatusException e)` around it does not compile. Catch `Exception` and read `io.grpc.Status.fromThrowable(e).getCode()`.

The blocking facade has no cancellable wait. Run the startup wait on another thread and stop waiting for it:

```java
try {
    CompletableFuture.runAsync(store::awaitRegistration).get(30, TimeUnit.SECONDS);
} catch (TimeoutException timeout) {
    throw new IllegalStateException("Chronicle was not ready within 30 seconds", timeout);
} catch (ExecutionException failed) {
    throw new IllegalStateException("Chronicle refused the connection", failed.getCause());
}
```

Through the future a `ChronicleConnectionFailed` arrives as the cause of the `ExecutionException`. The thread running `awaitRegistration` stays blocked until the client connects and closing the client does not release it, so respond to the timeout by stopping the process. Neither a normal return nor a registration log line is readiness: check `isSuccess()` on every append result. Keep one client per process; never open a client per append or per request. After the first registration pass, an append made while the connection stands refused still throws `ChronicleConnectionFailed`, and one made during an outage throws a gRPC `StatusException` or waits.

## Endpoints, credentials and trust

- `ChronicleOptions.development()` targets localhost:35000 over TLS with development client credentials and certificate validation skipped. Do not use it for shared deployments.
- Direct URI shape: `chronicle://CLIENT_ID:CLIENT_SECRET@host-a,host-b:35000?skipTlsValidation=false`. Percent-encode individual credential components. Omitted credentials fall back to development credentials; `auth=none` explicitly disables token acquisition even if credentials were supplied. Never log the URI.
- `chronicle+srv://CLIENT_ID:CLIENT_SECRET@service.example?skipTlsValidation=false` resolves a single service name; add `srvNameServer` for private DNS. `loadBalancer=round-robin` or `random` changes multi-address selection from `least-connections`.
- TLS is enabled by default but validation is **skipped by default**. With validation enabled, use platform trust or `caCertificatePath` for custom authorities. For mutual TLS set `certificatePath` to PKCS#12 or PEM chain plus PKCS#8 key; `certificatePassword` unlocks protected material. Files must be readable at setup. `disableTls=true` uses plaintext, not merely relaxed certificate checks.
- `skipCompatibilityCheck=true` bypasses capability negotiation; use only under an independently checked compatibility contract. `skipKeepAlive=true` skips the managed session; reserve for workloads that do not need session monitoring or recovery.

## Workload options

The fluent methods return **new options**; pass the resulting object to `connect`. Use the `ChronicleOptions` constructor for settings without a fluent method, e.g. `new ChronicleOptions(options.getConnectionString(), "dispatch-worker")`. A stable program identifier attributes projection registrations; `Unknown` or blank does not.

- `withArtifactsFrom("dispatch")` restricts classpath discovery. For explicit discovery/activation inputs use the constructor order `(connectionString, programIdentifier, defaultSinkTypeId, autoDiscoverAndRegister, artifacts, artifactActivator, openTelemetry)` with application implementations of `IClientArtifacts` and `IArtifactActivator`. Auto-discovery and registration are on by default.
- `defaultSinkTypeId` defaults to `CHRONICLE_SINK_TYPE` or MongoDB. `withDefaultGraphSinkTypeId(graphSinkId)` changes the separate graph default (Neo4j).
- `withReadModelNamingPolicy(type -> type.getSimpleName())` selects container names; normally the read-model identifier (explicit override or class simple name) is used.
- `withMaxReceiveMessageSize(bytes)` changes the inbound cap from 100 MiB; `null` restores gRPC's 4 MiB default, not unlimited.
- `withMultiplexObservation(false)` opts out of shared observation streams. Leave enabled unless separate streams are required.
- `withAppendOutcomeObservers(observer)` sees every append result, accepted or rejected, before the append returns; a throwing observer is logged and skipped and does not change the result. In Spring Boot, declare `IAppendOutcomeObserver` beans.
- Supply an `OpenTelemetry` instance to direct client spans to application telemetry; otherwise the client uses global OpenTelemetry.

## Spring Boot ownership

Use `io.cratis:chronicle-spring-boot-starter`; inject `io.cratis.chronicle.spring.Chronicle` for blocking operations instead of opening or disposing a second client. The injected store resolves the namespace per use. Example properties:

```properties
cratis.chronicle.connection-string=${CHRONICLE_URI}
cratis.chronicle.event-store=Dispatch
cratis.chronicle.namespace=west
cratis.chronicle.artifact-packages=dispatch.events,dispatch.handlers
cratis.chronicle.registration-timeout=20s
```

Defaults: development connection, `Default` store and namespace, discovery in Boot application packages, Spring artifact activation (constructor injection). `program-identifier` overrides `spring.application.name`; `default-sink-type-id` overrides the environment. A unique `ReadModelNamingPolicy` bean overrides container naming. All Chronicle properties here use the `cratis.chronicle` prefix.

`namespace-resolution.strategy` defaults to `FIXED`. For authenticated tenancy choose `AUTHENTICATION` and `namespace-resolution.claim` (default `tenant_id`); `HTTP_HEADER` reads `namespace-resolution.http-header` (default `x-cratis-tenant-id`); `SUBDOMAIN` uses the request host. Accept only authorized routing information from trusted infrastructure. Supply an `IEventStoreNamespaceResolver` bean for custom routing. Every strategy except `FIXED` falls back to the `Default` namespace instead of failing: `AUTHENTICATION` when the request is unauthenticated or the token lacks the claim, `HTTP_HEADER` when the header is missing or blank, `SUBDOMAIN` for a host with two labels or fewer, and all three for work outside a request, such as a scheduled job or a reactor. So require authentication and reject a request without a valid tenant before it reaches Chronicle. In background work never use the injected store: obtain the store for a named namespace from the `IChronicleClient` bean. `cratis-platform-configure-environment` has the per-strategy fallback table and that background-work code.

Servlet filters provide request unit of work, causation and (with Spring Security) identity. Disable individual integrations only when the application supplies that context: `unit-of-work.enabled=false`, `causation.enabled=false`, `identity.enabled=false`. Resolve identity after authentication. With automatic registration enabled, startup waits up to `registration-timeout` (30 seconds by default); timeout allows startup with registration continuing, terminal rejection fails startup. Gate dependent traffic separately. `auto-discover-and-register=false` disables this startup wait too.

For namespaces and identity names use the bridges on the unwrapped store: `NamespacesServiceJavaBridge.getAll(store.unwrap().getNamespaces())` lists namespace names and `ensure(namespaces, "north")` creates one only when missing; ensure one intentionally, never per request. `IdentityManagerServiceJavaBridge.rename(store.unwrap().getIdentities(), subject, name)` changes the display name the kernel stores for an identity in this store and namespace.

## Startup errors and tracing

| Thrown by `registerAll()`; only written to standard error by the automatic pass | React |
| --- | --- |
| `ArtifactActivationFailed` | A discovered class has no usable constructor: give it a no-argument constructor or defaults, or configure an `IArtifactActivator` that resolves its dependencies |
| `ArtifactRegistrationFailed` | Some observers did not start; `failures` lists each `name` and `cause`. The others are running |
| `ProjectionRegistrationNotApplied` | The kernel accepted a projection but could not apply it; read `failure` and fix the definition |
| `ObserverHasNoHandlers`, `InvalidHandlerSignature` | A reactor or reducer has no handler, or a handler with parameters the client cannot supply; fix the method |

The client emits OpenTelemetry spans under the `io.cratis.chronicle` scope with no client setup when the application runs the OpenTelemetry SDK: `Chronicle append <EventType>`, `Chronicle appendMany`, `Chronicle observe <EventType>`, `Chronicle reduce <EventType>` and the `observe batch` / `reduce batch` variants. A refused append or throwing handler ends its span with an error. An observation span is **not** a child of the append span; correlate them by the `chronicle.event_source_id` attribute or the correlation ID.

## Not supported in this SDK

- Namespace removal or a blocking latest-registration-result inspector — use authorized administration tooling to remove a namespace and wait for registration in the app.
- Behavior-pattern queries — the pattern service has no blocking bridge; query from Kotlin code or another SDK.
- API-key authentication (parsed but rejected), borrowed-channel configuration, independent connection deadline or outbound message-size option — use client credentials and an owned connection; bound readiness externally and limit application payloads.
- Client configuration for event-types-only registration, retry budgets, job/serverless presets, artifact identity enforcement or client-wide observer concurrency (pin generations per observer with `@GenerationDelivery`) — manage registration ownership explicitly, supervise the process and validate contracts in tests.
- Process-wide options for serialization, concurrency, unit-of-work lifecycle, append-context enrichment or reactor outcomes — keep contracts explicit, select append options and transaction boundaries in application code, and use Spring request context where applicable.

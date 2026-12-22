<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Observability in Java

## Contents

- What this SDK emits
- Host setup
- Chronicle client spans
- Arc observations
- Correlation
- Event source ids
- Trace propagation
- Logs and client diagnostics
- Verify
- Not supported in this SDK

Java applications use the JVM Cratis libraries: the Chronicle client (blocking `io.cratis.chronicle.java` wrappers, or the `Chronicle` bean of the Chronicle Spring Boot starter) and Arc through its Spring Boot starters. Names such as `orders-api`, `RegisterOrder` and `OrderRegistered` are illustrative.

## What this SDK emits

| Source | Mechanism | Name |
| --- | --- | --- |
| Chronicle client | OpenTelemetry API spans (kinds Client and Consumer); no metrics, no logs | Scope `Cratis.Chronicle.Client` |
| Arc (Spring Boot) | Micrometer Observations, turned into spans and timers by the host's Micrometer handlers | `arc.command`, `arc.query`, `arc.observable.query`, `arc.authentication`, `arc.identity.details` |
| Arc correlation filter | Request header, response header, request attribute, MDC | `X-Correlation-ID`, MDC `arc.correlation_id` |

The client ships only the OpenTelemetry API and never starts an SDK. Its tracer comes from the `OpenTelemetry` set in `ChronicleOptions`, otherwise from `GlobalOpenTelemetry`, once that is registered, rather than when the client is built.

**Check the resolved `io.cratis:chronicle` version.** The names below are those of client 7.21.0 and later. The Arc Chronicle starter can resolve an older client, which uses the scope `io.cratis.chronicle` and `Chronicle …` span names, records raw event source ids and exception messages, leaves a rejected append's span unset, and sends no trace context to the kernel.

## Host setup

There is no subscription step: every tracer obtained from the registered SDK exports, including `Cratis.Chronicle.Client`. Choose one of:

- **SDK autoconfigure (default).** Add `io.opentelemetry:opentelemetry-sdk-extension-autoconfigure` and `io.opentelemetry:opentelemetry-exporter-otlp`, then call `AutoConfiguredOpenTelemetrySdk.initialize()` first thing in `main`. It reads the standard `OTEL_*` variables (`OTEL_SERVICE_NAME`, `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_PROTOCOL`, `OTEL_TRACES_SAMPLER`, `OTEL_PROPAGATORS`, …), registers the SDK globally and flushes on JVM shutdown. Set `OTEL_EXPORTER_OTLP_PROTOCOL` explicitly to match the collector port (`grpc` on 4317, `http/protobuf` on 4318).
- **OpenTelemetry Java agent.** Start the JVM with `-javaagent:<path>/opentelemetry-javaagent.jar` and the same `OTEL_*` variables; it registers globally before `main`. Never combine it with `initialize()`: the second global registration throws.

Plain JVM host:

```java
import io.cratis.chronicle.ChronicleOptions;
import io.cratis.chronicle.java.BlockingChronicleClient;
import io.opentelemetry.sdk.autoconfigure.AutoConfiguredOpenTelemetrySdk;

public final class OrdersWorker {
    public static void main(String[] args) {
        AutoConfiguredOpenTelemetrySdk.initialize();   // before any Chronicle call

        try (var client = BlockingChronicleClient.connect(ChronicleOptions.development())) {
            client.getEventStore("orders").getEventLog().append("order-42", new OrderRegistered("standard"));
        }
    }
}
```

Spring Boot host with the Arc and Chronicle starters: the Chronicle starter builds `ChronicleOptions` without any `OpenTelemetry`, so the client uses the global instance. An SDK that exists only as a Spring bean leaves Chronicle spans silently unexported. Register one SDK globally and give the same instance to Spring, so the Micrometer tracing bridge (Arc and HTTP spans) and the Chronicle client share one trace:

```java
@SpringBootApplication
public class OrdersApi {
    public static void main(String[] args) {
        AutoConfiguredOpenTelemetrySdk.initialize();
        SpringApplication.run(OrdersApi.class, args);
    }

    @Bean
    OpenTelemetry openTelemetry() {
        return GlobalOpenTelemetry.get();
    }
}
```

Pass a non-global instance only when the host must not register globally. Java has no fluent method for it: use the constructor, then apply any `with…` calls afterwards, because the constructor drops them:

```java
ChronicleOptions defaults = ChronicleOptions.development();
ChronicleOptions options = new ChronicleOptions(
        defaults.getConnectionString(), defaults.getProgramIdentifier(), defaults.getDefaultSinkTypeId(),
        defaults.getAutoDiscoverAndRegister(), defaults.getArtifacts(), defaults.getArtifactActivator(),
        openTelemetry);
```

Reducer folds that serve read-model reads still use the global instance, so prefer global registration.

## Chronicle client spans

| Span | When | Attributes |
| --- | --- | --- |
| `cratis.chronicle.client.event_sequence.append` | One append | `cratis.event_type.id`, `cratis.event_type.generation`, `cratis.event_sequence.id`, `cratis.event_store.name`, `cratis.event_store.namespace` |
| `cratis.chronicle.client.event_sequence.schedule_append` | `scheduleAppend` | as for append |
| `cratis.chronicle.client.event_sequence.compensate` | `compensate` | as for append |
| `cratis.chronicle.client.event_sequence.append_many` | A batch, including a unit-of-work commit | `cratis.event_sequence.id`, `cratis.event_store.name`, `cratis.event_store.namespace`, `cratis.event.count` |
| `cratis.chronicle.client.reactor.handle` | A reactor handles one event (middlewares included) or a batch | `cratis.observer.id`, `cratis.observer.type`, `cratis.event_sequence.id`; one event: `cratis.event_type.id`, `cratis.event_type.generation`, `cratis.event_sequence.number`, `cratis.replay`; batch: `cratis.event.count` |
| `cratis.chronicle.client.reducer.handle` | A reducer folds one event or a batch | as for reactors |

- `cratis.correlation_id` is on every append span and on single-event reactor and reducer spans, not on batch handler spans.
- The older `chronicle.*` attributes are still emitted beside these, but are deprecated and will be removed. Do not build on them.
- The span is current while its work runs, so an outgoing call made inside a reactor nests under the reactor span.
- An append nests under whatever span is current, such as the Arc command span. A reactor or reducer span is a root, not a child of the append that caused it; join them by `cratis.correlation_id`.
- A rejected append (constraint violation, concurrency violation or append error, where `AppendResult.isSuccess()` is false) sets status Error with `error.type=rejected`. A thrown failure (authorization refusal, kernel or transport error, handler exception) sets status Error with the exception class in `error.type` and in an `exception` event; message and stack are never recorded. The outcome is in `cratis.chronicle.event_sequence.outcome` or `cratis.chronicle.observer.outcome`.
- Name constants: `WellKnownTelemetryNames` (`io.cratis.chronicle.diagnostics`), such as `SCOPE`, `APPEND` and `OBSERVER_ID`. All are strings.
- To add application data to reactor spans, implement `BlockingReactorMiddleware` (discovered like other artifacts). Keep its `beforeInvoke`/`afterInvoke` quick, because they block the handler; `afterInvoke` runs whether the handler returned or threw.

## Arc observations

Add `io.cratis:arc-observability-spring-boot-starter` next to the Arc Spring Boot starter. It activates only when the context has a Micrometer `ObservationRegistry` (Spring Boot Actuator provides one). For spans, add a Micrometer tracing bridge such as the OpenTelemetry one; for metrics, add a Micrometer registry. The starter never chooses an exporter.

```yaml
cratis:
  arc:
    observability:
      enabled: true                      # false leaves the pipeline undecorated
      correlation-baggage-enabled: true  # false when the host owns baggage
      correlation-logging-enabled: true  # false when the host owns MDC
```

| Observation (`ArcObservationNames`) | Operation (`arc.operation`) | Other tags | Outcomes (`arc.outcome`) |
| --- | --- | --- | --- |
| `arc.command` | `execute`, `validate` | `arc.artifact` (fully qualified command class) | `success`, `invalid`, `unauthorized`, `error`, `cancelled` |
| `arc.query` | `perform` | `arc.query` | `success`, `invalid`, `unauthorized`, `not_ready`, `error`, `cancelled` |
| `arc.observable.query` | `open`, `subscription`, `emission` | `arc.query` | open: `opened` or a query outcome; subscription: `completed`, `cancelled`, `error`; emission: a query outcome |
| `arc.authentication` | `authenticate` | none | `authenticated`, `rejected`, `anonymous`, `error`, `cancelled` |
| `arc.identity.details` | `provide` | none | `authorized`, `unauthorized`, `error`, `cancelled` |

- The span name is the contextual name, for example `execute com.example.orders.RegisterOrder` or `perform <query name>`. A subscription observation lasts for the subscription's lifetime, and each pushed result is its own emission.
- Only `error` and thrown failures mark the observation as failed; `invalid`, `unauthorized` and `not_ready` do not. A Chronicle constraint or concurrency violation in a command surfaces as `invalid`, and an append error as `error`.
- With Micrometer's default meter handler, each observation becomes a timer named after it (`arc.command`, …) with the tags above and an `error` tag. Count rejections and errors per command from that timer's count by `arc.outcome`.
- The tag keys are constants in `ArcObservationTags` (`OPERATION`, `ARTIFACT`, `QUERY`, `OUTCOME`, `CORRELATION_ID`). Arc's observations never record command values, query arguments, tenant, user, claims, headers or cookies. With OpenTelemetry on the classpath, `ArcObservabilityAutoConfiguration` also registers `OpenTelemetryAuditTelemetry`, which tags the current span of every admitted request with `cratis.tenant`, `cratis.rehearsal` and `cratis.selection.elevated`, and adds a `cratis.audit` span event per audited action, so the tenant does reach spans.

## Correlation

- **Request filter (Arc Spring Boot starter).** It reads the header `cratis.arc.correlation-header` (default `X-Correlation-ID`) and reuses the value only when it is a UUID, otherwise it creates one. It echoes the value in the response, stores it as a request attribute and puts it in MDC under `arc.correlation_id` while the filter chain runs. Read it with `ArcCorrelation.of(request)`, which returns null only if the filter did not run; `ArcCorrelation.LOGGING_KEY` names the MDC key.
- **Observations.** The id is placed in the observation context under `arc.correlation_id`, never as a tag. The observability starter also puts it in MDC on every coroutine resume, and in OpenTelemetry baggage under `arc.correlation_id` when the OpenTelemetry API is present. Both are restored afterwards.
- **Events.** Arc commands pass the id to Chronicle with every append, and reactors read it back with `EventContext.getCorrelationId()`. A direct append outside an Arc command uses the calling thread's correlation id (`CorrelationIdManagerKt.getCorrelationIdManager()`), which is random unless set. Pass the request's id explicitly:

```java
var options = new AppendOptionsBuilder().correlationId(ArcCorrelation.of(request)).build();
chronicle.append(orderId, new OrderRegistered("express"), options);
```

- **Reactor logs.** Carry the stored id into logs from a middleware:

```java
public class CorrelatedReactorLogs implements BlockingReactorMiddleware {
    public void beforeInvoke(EventContext context, Object event) {
        MDC.put(ArcCorrelation.LOGGING_KEY, context.getCorrelationId().toString());
    }

    public void afterInvoke(EventContext context, Object event) {
        MDC.remove(ArcCorrelation.LOGGING_KEY);
    }
}
```

Print it with `%X{arc.correlation_id}` in the log pattern.

- **Work you start yourself.** In an Arc Spring Boot host, pass the request's id explicitly as shown above. Outside Arc (non-Arc entry points, workers, executor tasks), bind the Fundamentals `CorrelationIdContext.shared()`, the context Chronicle's `correlationIdManager` uses, when the work starts, and clear it in `finally`; how it behaves across threads is in `cratis-fundamentals-concept`, `references/java-primitives.md` (Correlation id).

## Event source ids

The client never records event source ids on spans and has no mode setting. Correlate by `cratis.correlation_id`. Only a client older than 7.21.0 records the raw `chronicle.event_source_id`. While a host resolves such a client and ids can identify a person, replace them in the SDK before export. The processor below produces the kernel's `Hashed` value: HMAC-SHA256 over the UTF-8 id, keyed with the UTF-8 key (at least 32 characters), first 16 bytes as 32 lowercase hex characters. Give it the kernel's key from a secret store. To get the effect of `Omitted`, set a constant instead of the hash.

```java
final class HashedEventSourceIds implements SpanProcessor {
    private static final AttributeKey<String> EVENT_SOURCE_ID = AttributeKey.stringKey("chronicle.event_source_id");
    private final SecretKeySpec key;

    HashedEventSourceIds(String key) {
        if (key.length() < 32) throw new IllegalArgumentException("The hash key needs at least 32 characters.");
        this.key = new SecretKeySpec(key.getBytes(StandardCharsets.UTF_8), "HmacSHA256");
    }

    @Override public void onStart(Context parentContext, ReadWriteSpan span) {
        String id = span.getAttribute(EVENT_SOURCE_ID);
        if (id != null) span.setAttribute(EVENT_SOURCE_ID, hash(id));
    }

    @Override public boolean isStartRequired() { return true; }
    @Override public void onEnd(ReadableSpan span) { }
    @Override public boolean isEndRequired() { return false; }

    private String hash(String id) {
        try {
            Mac mac = Mac.getInstance("HmacSHA256");
            mac.init(key);
            return HexFormat.of().formatHex(mac.doFinal(id.getBytes(StandardCharsets.UTF_8)), 0, 16);
        } catch (GeneralSecurityException e) {
            throw new IllegalStateException(e);
        }
    }
}
```

Register it in place of `initialize()`:

```java
AutoConfiguredOpenTelemetrySdk.builder()
        .addTracerProviderCustomizer((tracing, config) ->
                tracing.addSpanProcessorFirst(new HashedEventSourceIds(hashKey)))
        .setResultAsGlobal()
        .build();
```

With the Java agent, do the same in an agent extension, or delete or hash the attribute in the collector.

## Trace propagation

The client injects the current span's trace context into every gRPC call, using the propagators of the `OpenTelemetry` in `ChronicleOptions`, otherwise the global one. With W3C propagators, the kernel's spans join the application's trace. Of the caller's baggage, only a `cratis.correlation_id` that is a valid UUID is sent.

## Logs and client diagnostics

The Chronicle client writes connection, registration and observer-handling failures to standard error with prefixes such as `[Chronicle]`, `[ReactorsService]` and `[ReducersService]`, not through SLF4J. Collect the process's standard error. Arc logging correlation goes through SLF4J MDC, as described under Correlation.

## Verify

Send one `RegisterOrder` command. Done when one trace holds:

- the HTTP server span,
- `execute com.example.orders.RegisterOrder` with `arc.outcome=success`,
- under it, `cratis.chronicle.client.event_sequence.append` (or `append_many` when the command commits a unit of work),

and the `arc.command` timer has a point for that artifact. Expect the kernel's append span in the same trace when the kernel exports. If a Chronicle span is missing, check first that the SDK was registered globally before the first Chronicle call.

## Not supported in this SDK

- One-call Cratis setup and composing with an existing builder: use `AutoConfiguredOpenTelemetrySdk` or the Java agent, as in Host setup.
- Health-check filtering: register a Micrometer `ObservationPredicate`, or drop those spans in the sampler or collector.
- Cratis metric views, series limits and the exception-detail switch: configure Micrometer `MeterFilter`s or SDK views yourself. Client spans carry only the exception class.
- `cratis.arc.*` spans and metrics (`cratis.arc.command.duration`, `cratis.arc.command.outcomes`, observable query metrics): use the `arc.*` observations and timers above.
- Pipeline-stage spans, controller-action spans, and validation or authorization span events: use the operation's `arc.outcome`, and Spring's own HTTP observations for controllers.
- The `append_rejected` outcome and `_other` name folding: rejections show as `invalid` or `error`, and `arc.artifact` is bounded by the set of command classes.
- Read-protection counter and database client metrics: none.
- Unit-of-work commit and rollback spans, read-side operation spans, client metrics and client span naming mode: none. Commits appear as `append_many` spans.
- Event source id modes: none; see Event source ids.
- `cratis.correlation_id` on Arc spans: only Chronicle client spans carry it. In Arc the id is `arc.correlation_id` in MDC, baggage and the observation context.
- Client diagnostics logger: collect standard error.

<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Observability in Go

## Contents

- What Go gives you
- Set up the providers
- Arc: trace HTTP requests
- Arc: logs and correlation
- Arc: operation diagnostics
- Trace propagation
- Chronicle: client diagnostics logger
- Event source ids
- Shutdown order
- Verify the result
- Not supported in this SDK

## What Go gives you

Neither Arc for Go nor the Chronicle Go client depends on OpenTelemetry or emits OpenTelemetry signals of its own. The application owns the providers, the propagator and two standard wrappers:

| Signal | Source |
| --- | --- |
| One server span per HTTP request into Arc | `otelhttp` around the Arc application |
| One client span per gRPC call or stream to the kernel, with W3C trace context sent along | `otelgrpc` stats handler on the Chronicle client |
| Command and query outcomes, durations and observable-query phases per artifact | Arc's in-process `observability.Recorder`, exported by the application (see Arc: operation diagnostics) |
| Request, lifecycle and failure logs | The `*slog.Logger` you give Arc and the Chronicle client |
| Correlation id | Arc's ingress header, carried in the context into every Chronicle append |

There are no `cratis.*` span names, Cratis tracer or meter scopes to subscribe, or `cratis.arc.*` metrics in this SDK. The names `orders-api`, `RegisterOrder`, `acme.orders.*` and `/healthz` below are illustrative.

## Set up the providers

Prerequisites (application `go.mod`): `go.opentelemetry.io/otel`, `go.opentelemetry.io/otel/sdk`, `go.opentelemetry.io/otel/sdk/metric`, `go.opentelemetry.io/otel/exporters/otlp/otlptrace/otlptracegrpc`, `go.opentelemetry.io/otel/exporters/otlp/otlpmetric/otlpmetricgrpc`, `go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp` and `go.opentelemetry.io/contrib/instrumentation/google.golang.org/grpc/otelgrpc`.

Create the providers before building Arc or the Chronicle client:

```go
import (
    "context"
    "errors"
    "time"

    "go.opentelemetry.io/otel/exporters/otlp/otlpmetric/otlpmetricgrpc"
    "go.opentelemetry.io/otel/exporters/otlp/otlptrace/otlptracegrpc"
    "go.opentelemetry.io/otel/propagation"
    sdkmetric "go.opentelemetry.io/otel/sdk/metric"
    sdktrace "go.opentelemetry.io/otel/sdk/trace"
)

type telemetry struct {
    traces     *sdktrace.TracerProvider
    metrics    *sdkmetric.MeterProvider
    propagator propagation.TextMapPropagator
}

func newTelemetry(ctx context.Context) (*telemetry, error) {
    spans, err := otlptracegrpc.New(ctx)
    if err != nil {
        return nil, err
    }
    points, err := otlpmetricgrpc.New(ctx)
    if err != nil {
        return nil, errors.Join(err, spans.Shutdown(ctx))
    }
    return &telemetry{
        traces:     sdktrace.NewTracerProvider(sdktrace.WithBatcher(spans)),
        metrics:    sdkmetric.NewMeterProvider(sdkmetric.WithReader(sdkmetric.NewPeriodicReader(points))),
        propagator: propagation.TraceContext{},
    }, nil
}

// shutdown flushes with a fresh budget, even when the app context is cancelled.
func (t *telemetry) shutdown() error {
    ctx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
    defer cancel()
    return errors.Join(t.traces.Shutdown(ctx), t.metrics.Shutdown(ctx))
}
```

Defaults that matter:

- The exporters read the standard `OTEL_EXPORTER_OTLP_*` variables, including per-signal endpoints. Set `OTEL_SERVICE_NAME=orders-api` in deployment; without `WithResource` both providers use the default resource, which reads `OTEL_SERVICE_NAME` and `OTEL_RESOURCE_ATTRIBUTES`. A resource you build yourself replaces that default unless you merge it.
- The tracer provider samples `ParentBased(AlwaysSample)` unless `OTEL_TRACES_SAMPLER` says otherwise; `sdktrace.WithSampler` overrides the variable.
- The periodic reader exports every 60 seconds (`OTEL_METRIC_EXPORT_INTERVAL`), and each instrument keeps at most 2000 series per collection (`sdkmetric.WithCardinalityLimit`). Histogram buckets come from `sdkmetric.WithView`.
- The Go SDK has no `OTEL_SDK_DISABLED` switch: to run without telemetry, do not install the providers.
- Pass the providers and propagator explicitly to every wrapper below. Unconfigured, `otelhttp` and `otelgrpc` fall back to the global ones, and the global propagator is a no-op until set, so trace context silently stops at the process boundary.
- Use only `propagation.TraceContext{}`. Adding the baggage propagator forwards whatever baggage a caller sends to the kernel.

## Arc: trace HTTP requests

`app.Run` and `app.Serve` serve the unwrapped application. To trace, start Arc yourself and serve the wrapped handler from your own `http.Server`:

```go
import (
    "net/http"

    arc "github.com/cratis/arc.go"
    "go.opentelemetry.io/contrib/instrumentation/net/http/otelhttp"
)

func Instrument(app *arc.Application, tel *telemetry) http.Handler {
    routes := make(map[string]bool)
    for _, endpoint := range app.Endpoints() {
        routes[endpoint.Method+" "+endpoint.Path] = true
    }
    return otelhttp.NewHandler(app, "arc",
        otelhttp.WithTracerProvider(tel.traces),
        otelhttp.WithMeterProvider(tel.metrics),
        otelhttp.WithPropagators(tel.propagator),
        otelhttp.WithFilter(func(r *http.Request) bool { return r.URL.Path != "/healthz" }),
        otelhttp.WithSpanNameFormatter(func(_ string, r *http.Request) string {
            if name := r.Method + " " + r.URL.Path; routes[name] {
                return name
            }
            switch r.Method {
            case http.MethodGet, http.MethodHead, http.MethodPost, "QUERY":
                return r.Method
            }
            return "HTTP"
        }),
    )
}
```

```go
if err := app.Start(ctx); err != nil {
    return err
}
server := &http.Server{Addr: ":8080", Handler: Instrument(app, tel), ReadHeaderTimeout: 5 * time.Second, ReadTimeout: 30 * time.Second, WriteTimeout: 30 * time.Second, IdleTimeout: time.Minute}
```

- An incoming `traceparent` becomes the parent of the server span, and command and query handlers receive that span in their `ctx`: pass that `ctx` on to Chronicle so the append joins the trace.
- The span name formatter is required because Arc routes requests itself: without it every span is named after the method only, and `QUERY` requests are named `HTTP`. Unmapped paths keep a bounded name, so a caller cannot create unbounded span names.
- A `QUERY` request records `http.request.method` as `_OTHER` and `http.request.method_original` as `QUERY`; query your backend on the original method.
- `WithFilter` keeps the host's own probe routes out of traces (return `true` to trace a request); nothing is filtered by default.
- An SSE or WebSocket observable query is one request: its server span lasts as long as the stream.

## Arc: logs and correlation

Arc logs nothing unless `arc.Options.Logger` is set; it never falls back to `slog.Default`. With a logger it writes, always with the request `ctx`, among others (rehearsal audits also log `Audit <action>` at Info with `subject` and `tenant`):

| Level | Message | Fields |
| --- | --- | --- |
| Debug | `Arc HTTP request completed` | `method`, `route` (the route, `unmatched` otherwise), `status`, `duration`, `correlationId` |
| Error | `Command callback failed` | `command`, `correlationId`, `error` |
| Error | `query failed`, `observable query failed` | `query`, `error` |
| Error | `Chronicle outcome unknown; reconcile before resubmission` | `correlationId`, `store`, `namespace`, `sequence` |

Set `arc.Options.Telemetry` to an `auditing.Telemetry` adapter to tag each admitted request span with `cratis.tenant`, `cratis.rehearsal` and `cratis.selection.elevated` and to add `cratis.audit` span events; nil leaves them out.

`error` holds your callback's error value. Where logs leave the machine and errors can carry sensitive text, reduce that attribute to the error type in your handler.

Because these records carry the request `ctx`, one `slog.Handler` wrapper puts the trace on Arc's logs and your own. Give the same logger to the Chronicle client so all logs share one destination and format:

```go
import (
    "context"
    "log/slog"

    "go.opentelemetry.io/otel/trace"
)

type traceHandler struct{ slog.Handler }

func (h traceHandler) Handle(ctx context.Context, record slog.Record) error {
    if span := trace.SpanContextFromContext(ctx); span.IsValid() {
        record.AddAttrs(slog.String("traceId", span.TraceID().String()), slog.String("spanId", span.SpanID().String()))
    }
    return h.Handler.Handle(ctx, record)
}

func (h traceHandler) WithAttrs(attrs []slog.Attr) slog.Handler { return traceHandler{h.Handler.WithAttrs(attrs)} }
func (h traceHandler) WithGroup(name string) slog.Handler       { return traceHandler{h.Handler.WithGroup(name)} }
```

```go
logger := slog.New(traceHandler{slog.NewJSONHandler(os.Stdout, &slog.HandlerOptions{Level: slog.LevelInfo})})
builder, err := arc.NewBuilder(arc.Options{Logger: logger, Diagnostics: recorder})
```

Use the `...Context` logging methods in application code, or the handler has no trace to add. The request log is Debug: lower the level to see it.

Correlation:

- Arc reads `HTTPOptions.CorrelationHeader` (default `correlation.DefaultHeader`, `X-Correlation-ID`). Exactly one valid value is reused; otherwise Arc reuses an id already in the context or generates one. It always echoes the id in the response header.
- The id lives in the shared Cratis context key, so the Chronicle client attaches it to every append made with the handler's `ctx`. Do not set it again.
- Read it with `correlation.FromContext(ctx)` (package `github.com/cratis/arc.go/correlation`) and log it as `correlationId` in application records.
- To search spans by it, set it on the server span from a handler: `trace.SpanFromContext(ctx).SetAttributes(attribute.String("cratis.correlation_id", correlation.FromContext(ctx).String()))`. Arc does not do this itself, and never puts it in baggage.

## Arc: operation diagnostics

Arc counts every command and query outcome, with durations, per registered artifact in an in-process recorder. Enable it with `arc.Options.Diagnostics` and export it as OpenTelemetry metrics, events or the protected query health endpoint: see [Arc diagnostics](go-arc-diagnostics.md).

## Trace propagation

Attach an `otelgrpc` client handler with `chronicle.WithGRPCStatsHandler`. It instruments every connection the client owns, including replacements on reconnect, and sends the active W3C trace context to the kernel, so the kernel's append span joins the command's trace.

```go
import (
    "log/slog"

    chronicle "github.com/cratis/chronicle.go"
    "go.opentelemetry.io/contrib/instrumentation/google.golang.org/grpc/otelgrpc"
    "go.opentelemetry.io/contrib/instrumentation/google.golang.org/grpc/otelgrpc/filters"
)

func newClient(tel *telemetry, logger *slog.Logger, options ...chronicle.ClientOption) (*chronicle.Client, error) {
    handler := otelgrpc.NewClientHandler(
        otelgrpc.WithTracerProvider(tel.traces),
        otelgrpc.WithMeterProvider(tel.metrics),
        otelgrpc.WithPropagators(tel.propagator),
        // Session stream and keep-alives: one span per session plus a root trace per ping.
        otelgrpc.WithFilter(filters.Not(filters.ServiceName("Cratis.Chronicle.Contracts.Clients.ConnectionService"))),
    )
    return chronicle.NewClient(append(options,
        chronicle.WithGRPCStatsHandler(handler),
        chronicle.WithLogger(logger),
    )...)
}
```

- This is connection instrumentation: one client span per RPC, named after the gRPC method (an append is `Cratis.Chronicle.Contracts.Sequences.EventSequences/Append`, a batch `.../AppendMany`). Streams, such as observer subscriptions, are one span for the stream's lifetime, never one per event or handler call.
- The same handler records gRPC client metrics such as `rpc.client.call.duration` on the meter provider you pass.
- Only calls made with a context that carries the handler's span join its trace. A `context.Background()` append starts a new root trace.
- The handler must be safe for concurrent calls, return promptly, keep the context's cancellation and values, and never call blocking client methods such as `Close`. Chronicle never closes it or its providers. The last `WithGRPCStatsHandler` wins; nil is invalid.
- `WithGRPCStatsHandler` cannot be combined with `WithGRPCConnection`. When you lend the client your own connection, instrument it where you dial it with `grpc.WithStatsHandler(handler)`.

## Chronicle: client diagnostics logger

`chronicle.WithLogger(logger)` routes the client's lifecycle and observer diagnostics into your logging. Without it the client captures `slog.Default()` when it is created; a final nil logger is invalid. `reactors.WithLogger` and `reducers.WithLogger` override it for one reactor or reducer.

| Level | Messages |
| --- | --- |
| Info | `client connected`, `client reconnect scheduled`, `client closed` |
| Warn | `client connection ended`, `kernel no longer knows the connection; reconnecting`, `observer stream ended; resubscribing`, `reactor handler shadowed`, `reducer fold shadowed` |
| Error | `client preparation failed`, `connection hook panicked`, `reactor partition failed`, `reactor after middleware failed`, `reactor replay notification failed`, `reactor replay notification activation failed`, `reducer operation failed`, `reducer replay notification failed`, `read-model reactor failed (not retried)`, `read-model error reporter panicked` |

Every record carries only `operation`, `stage` and `category`, where `category` is `none`, `canceled`, `deadline`, `end_of_stream`, `panic` or `failure`. Error text, artifact names, metadata and payloads are never logged, so a `failure` points you at the operation and stage, not the cause. The handler must be concurrency-safe and non-blocking, and must not call `Client.Close`. Lifecycle records use the client's own context, so they carry no trace.

## Event source ids

The Go client has no event source id mode. Its gRPC spans carry the method and status, never request content, so no event source id appears in the application's traces: the equivalent of `Omitted`. Keep it that way: do not add an event source id to your own spans or as a metric dimension. The kernel applies its own mode to its spans (see `references/chronicle-kernel-export.md`).

## Shutdown order

Close the Chronicle client and stop Arc and the HTTP server first, then shut the providers down with a fresh bounded context. Reversed, the spans that end during shutdown, such as observer stream spans, are lost. Neither library ever shuts a provider down. Go's `defer` order gives this naturally:

```go
tel, err := newTelemetry(ctx)
if err != nil {
    return err
}
defer func() { err = errors.Join(err, tel.shutdown()) }() // deferred first, runs last

client, err := newClient(tel, logger)
if err != nil {
    return err
}
defer func() { err = errors.Join(err, client.Close()) }()
```

Stop the HTTP server and Arc together: call `server.Shutdown` and `app.Shutdown` concurrently, each with its own fresh bounded context, and wait for both. Waiting for HTTP first hangs until the deadline while an observable stream is open, because Arc's shutdown is what cancels it.

## Verify the result

Send one `RegisterOrder` command that appends an event. Done when the backend shows:

- one trace with the server span named after the command's Arc route, a client span `Cratis.Chronicle.Contracts.Sequences.EventSequences/AppendManyForEventSources` under it (`…/AppendManyForEventSourcesWithNamedTags` when events carry named tags), even for a single event, and the kernel's `cratis.chronicle.event_sequence.append_many` under that (when the kernel exports to the same collector);
- a point on your recorder-backed operations metric for the command with outcome `success` (see [Arc diagnostics](go-arc-diagnostics.md));
- the `Arc HTTP request completed` log record (at Debug) with the same `traceId` and the `correlationId` echoed in the response.

If something is missing:

| Symptom | Cause |
| --- | --- |
| Nothing exported | Exporter endpoint or sampler; the providers were never passed to the wrappers; the process exited without `shutdown` |
| Every span named `GET`, `POST` or `HTTP` | No span name formatter |
| Server span and client span in separate traces | The append used a context not derived from the handler's `ctx` |
| Client span present, kernel span missing | No propagator passed (the global one is a no-op), or the kernel does not export (see `references/chronicle-kernel-export.md`) |
| Recorder metrics missing | `Diagnostics` not set, callback not registered, or the 60-second export interval has not elapsed |

Then follow `references/troubleshooting.md`.

## Not supported in this SDK

- One-call setup, composing with an existing builder, metric views and policies, an exception-details logging option and built-in health-check filtering: configure the OpenTelemetry Go SDK directly as above (`sdkmetric.WithView`, `sdkmetric.WithCardinalityLimit`, `otelhttp.WithFilter`) and filter log attributes in your `slog.Handler`.
- Cratis tracer and meter scopes: there are none to subscribe; signals come from `otelhttp`, `otelgrpc` and your own meter.
- Arc command, query, validator, identity and controller spans, the outcome and query-transport span attributes, `cratis.arc.*` duration histograms and counters, validation and authorization span events, the read-protection counter, database client metrics, and published name constants: use the server span plus the recorder's outcome, transport and phase per artifact (see Arc diagnostics). The recorder's `observability` enums and `correlation.DefaultHeader` are the constants to use in code.
- Correlation id in baggage or as a built-in span attribute: log it, or set the attribute yourself as shown.
- Chronicle append, unit-of-work, reactor, reducer and read-side spans, the client span naming mode and Chronicle client metrics: use the `otelgrpc` RPC spans and `rpc.client.*` metrics. To time handler work, start a span from your own tracer inside the reactor or reducer, with its incoming `ctx`.
- Event source id modes (`Raw`, `Hashed`): ids are never recorded by the client.

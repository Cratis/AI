<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Arc operation diagnostics in Go

## Contents

- Enable the recorder
- What is recorded
- Bounds and the _other label
- Export as OpenTelemetry metrics
- Ship individual observations
- Query health endpoint
- Gotchas

Arc for Go emits no command or query spans or metrics. Its stand-in is `observability.Recorder` (package `github.com/cratis/arc.go/observability`): an in-process, bounded recorder that counts every command and query outcome with cumulative durations per registered artifact. It never calls your code while a request runs; you export on your own schedule. The names `acme.orders.*` and `Operations` below are illustrative.

## Enable the recorder

```go
recorder, err := observability.NewRecorder(observability.Options{})
if err != nil {
    return err
}
builder, err := arc.NewBuilder(arc.Options{Logger: logger, Diagnostics: recorder})
```

The builder hands the recorder to its command and query pipelines, which register their command and query names when they build. HTTP ingress also records matched requests that fail before dispatch: credential failures, command body decode failures and query reader failures. Pipelines you build yourself take it through `commands.PipelineOptions.Diagnostics` and `queries.PipelineOptions.Diagnostics`. A nil `Diagnostics` disables recording.

## What is recorded

Each `observability.Observation` holds copied scalars only, never a payload, argument, principal or error value:

| Field | Values |
| --- | --- |
| `Artifact` | The registered command or query name, or `observability.Other` (`_other`) |
| `Operation` | `Command`, `Validate` (validate-only run), `Query` |
| `Transport` | `Unknown` (commands), `SnapshotTransport` (one-shot query), `ObservableTransport` |
| `Phase` | `Completed`; observable queries also `Opening`, `Consumption`, `FirstDelivery`, `Delivered`, `Joined`, `Cleanup` |
| `Outcome` | `Success`, `Validation`, `Authorization`, `AppendRejected`, `Cancelled`, `Error`; `Outcome.String()` gives `success`, `validation`, `authorization`, `append_rejected`, `cancelled`, `error` |
| `Seconds` | Elapsed time |

- Authorization takes precedence over other failures; `Cancelled` is a failure whose context was cancelled; `AppendRejected` is a constraint or concurrency rejection from Chronicle.
- Observable phases: `Opening` covers admission and source activation, `Consumption` one consumer's terminal outcome, `FirstDelivery` and `Delivered` acknowledged data results (suppressed, denied or failed deliveries do not count), `Joined` and `Cleanup` the time until the source and its resources are actually released.
- Only `Outcome` has a `String()`; map the other enums to your own lowercase values.

`Snapshot()` returns a detached copy: `Metrics` (one `Metric` per label combination: the embedded `Observation` whose `Seconds` is the cumulative sum, plus `Count`), `Events` (queued observations in order), `Dropped`, `ExportErrors` and `ExportPanics`.

## Bounds and the _other label

| `observability.Options` | Default | Maximum |
| --- | --- | --- |
| `ArtifactLimit` | 1000 registered names | 1000 |
| `EventCapacity` | 256 queued observations | 65536 |

Values outside these ranges make `NewRecorder` fail. Unknown names, names past the limit and names longer than 512 bytes are labelled `_other`, so request input never grows the label set. One recorder may be shared by several pipelines; the limits are recorder-wide and earlier registrations win. Metrics are cumulative and never dropped. The event ring is separate: when full, new events are dropped and counted in `Dropped`; `Delivered` phases update metrics only.

## Export as OpenTelemetry metrics

Publish the cumulative series through observable counters on your own meter. The SDK reads the snapshot at each collection:

```go
import (
    "context"

    "github.com/cratis/arc.go/observability"
    "go.opentelemetry.io/otel/attribute"
    "go.opentelemetry.io/otel/metric"
)

var (
    operations = [...]string{observability.Command: "command", observability.Validate: "validate", observability.Query: "query"}
    transports = [...]string{observability.Unknown: "none", observability.SnapshotTransport: "snapshot", observability.ObservableTransport: "observable"}
    phases     = [...]string{observability.Completed: "completed", observability.Opening: "opening", observability.Consumption: "consumption",
        observability.FirstDelivery: "first_delivery", observability.Delivered: "delivered", observability.Joined: "joined", observability.Cleanup: "cleanup"}
)

func ExportArcMetrics(meter metric.Meter, recorder *observability.Recorder) (metric.Registration, error) {
    count, err := meter.Int64ObservableCounter("acme.orders.arc.operations",
        metric.WithUnit("{operation}"), metric.WithDescription("Arc operations by artifact, phase and outcome"))
    if err != nil {
        return nil, err
    }
    seconds, err := meter.Float64ObservableCounter("acme.orders.arc.operation.time",
        metric.WithUnit("s"), metric.WithDescription("Cumulative Arc operation time"))
    if err != nil {
        return nil, err
    }
    return meter.RegisterCallback(func(_ context.Context, observer metric.Observer) error {
        for _, series := range recorder.Snapshot().Metrics {
            labels := metric.WithAttributes(
                attribute.String("acme.orders.arc.artifact", series.Artifact),
                attribute.String("acme.orders.arc.operation", operations[series.Operation]),
                attribute.String("acme.orders.arc.transport", transports[series.Transport]),
                attribute.String("acme.orders.arc.phase", phases[series.Phase]),
                attribute.String("acme.orders.arc.outcome", series.Outcome.String()),
            )
            observer.ObserveInt64(count, int64(series.Count), labels)
            observer.ObserveFloat64(seconds, series.Seconds, labels)
        }
        return nil
    }, count, seconds)
}
```

Call it once with `tel.metrics.Meter("Acme.Orders")` after creating the recorder, and `Unregister` the registration on shutdown. The recorder keeps sums, not buckets: chart rates and the mean (`time / operations`), not percentiles. Never put `cratis.` names on these instruments; they are the application's. Every label is a bounded category; the artifact label stays bounded because of `_other`. Many artifacts times phases and outcomes can pass the provider's 2000-series limit per instrument; raise `sdkmetric.WithCardinalityLimit` or lower `ArtifactLimit`.

## Ship individual observations

`Drain(limit, observe)` removes up to `limit` queued events, releases the lock, then calls `observe` synchronously for each. Removed events are never retried; callback errors and panics are counted (in the returned `DrainReport` and in `ExportErrors`/`ExportPanics`) without keeping their values. The recorder starts no goroutines and has no timeout: call `Drain` from your own ticker goroutine and own its cancellation and I/O. A zero or negative limit, or a nil callback, removes nothing. Use it to turn observations into log records; for dashboards, the metrics above are enough and need no draining.

## Query health endpoint

For how many observable queries are opening, running, closing or still holding resources, enable the protected framework query:

```go
builder, err := arc.NewBuilder(arc.Options{
    Diagnostics: recorder,
    QueryHealth: &arc.QueryHealthOptions{Roles: []string{"Operations"}},
})
```

- It serves `/.cratis/queries/health` (and the hub query `arc.QueryHealthName`). GET returns the current sample; `Accept: text/event-stream` streams one sample per second; HEAD returns 202 without activating it; `QUERY` behaves like GET while the QUERY method is enabled. Responses are `Cache-Control: no-store, private`, and it is not in discovery catalogs.
- Access needs an authenticated principal with one of the roles, so an authentication handler must supply that role; otherwise 403. Roles must be non-empty, without surrounding whitespace and at most 512 bytes, or `NewBuilder` fails. Leaving `QueryHealth` nil registers nothing: the path is 404 in every environment.
- A sample (`arc.QueryHealth`) has `observations` (per query: `opening`, `running`, `closing`, `retained`, `delivered`; only queries that currently own an observation), `hubs` (`sse` and `websocket`: `connected`, `closing`), `openings` and `operations`. It never contains connection or query ids, principals, arguments, results or error text.
- Watch `retained`: observations whose cleanup has not finished are leaked sources. Hub operations and observations overlap; never add them together.
- Backend code can read it with `queries.Perform[arc.QueryHealth](ctx, app.Queries(), arc.QueryHealthName, queries.Request{})` using a context whose principal has the role.

## Gotchas

- A nil `*Recorder` and the zero value are disabled; always use `NewRecorder`.
- `Register` is for trusted names only; never pass request input. Arc's pipelines call it for you.
- `Snapshot` and `Drain` are safe from any goroutine; a blocked `Drain` callback blocks only its caller.
- The recorder is per process and resets on restart; counters exported from it start again from zero, which metric backends treat as a reset.

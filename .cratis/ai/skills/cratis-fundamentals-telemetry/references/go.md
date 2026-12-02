<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Application telemetry in Go

Not supported in this SDK: declared typed instruments, typed meters and activity sources, meter scopes and the Cratis host telemetry setup. Do this instead:

- Create instruments and spans with `go.opentelemetry.io/otel`: `otel.Meter("Contoso.Reporting")` and `otel.Tracer("Contoso.Reporting")`, held in package-level variables rather than created per call.
- Install the SDK providers and exporters, and name the signals, as `cratis-observability` describes for Go.

## Correlation ID

One operation carries one correlation ID in its `context.Context`, so its log records and stored events can be found together. Arc, Chronicle and Fundamentals share the same context entry: the ID that Arc resolves for a request is the one Chronicle records by default on the events appended with that context.

- In an Arc handler, read it with `correlation.FromContext(ctx)` from `github.com/cratis/arc.go/correlation`. Arc sets it for every request; see `cratis-observability`.
- Outside Arc (a worker, a job, a Chronicle-only service), set it yourself at the start of each unit of work with `github.com/cratis/fundamentals.go/correlation` (`concepts` is `github.com/cratis/fundamentals.go/concepts`), and pass the returned context to every call:

```go
id, err := concepts.NewUUID()
if err != nil {
	return err
}
ctx = correlation.WithID(ctx, id)
// later, anywhere below:
logger.InfoContext(ctx, "invoice exported", "correlationId", correlation.FromContext(ctx).String())
```

- At ingress (your own `net/http` middleware), parse incoming header text with `concepts.ParseUUID` (dashed 8-4-4-4-12 form only) and handle its error (reject or replace, as the boundary decides). It accepts the all-zero UUID, which `correlation.FromContext` cannot tell from an absent ID, so treat a parsed zero ID (`id.IsZero()`) like a missing one; generate one with `concepts.NewUUID` when none arrives, and check its error. Derive from the request's own context, `r.WithContext(correlation.WithID(r.Context(), id))`, never `context.Background()`, so cancellation and deadlines survive.
- `correlation.ID` is `concepts.UUID`. `FromContext` returns a single `ID`, the zero UUID when none is set; it never generates one. Test with `IsZero()`. There is no presence result: absence and an explicit zero both read as zero, so a boundary that must tell them apart tracks presence itself.
- `WithID` returns a derived context and leaves the parent unchanged. Setting the zero UUID hides an inherited ID.
- Both functions panic on a nil context.
- The Fundamentals package reads no headers and generates nothing: parsing an incoming header and choosing a fallback is the caller's job (Arc's package adds that for HTTP).
- A correlation ID is not identity, tenancy or authorization. Never trust a caller-supplied ID as proof of who called.

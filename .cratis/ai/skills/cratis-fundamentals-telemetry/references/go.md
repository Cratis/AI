<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Application telemetry in Go

Not supported in this SDK: declared typed instruments, typed meters and activity sources, meter scopes and the Cratis host telemetry setup. Do this instead:

- Create instruments and spans with `go.opentelemetry.io/otel`: `otel.Meter("Contoso.Reporting")` and `otel.Tracer("Contoso.Reporting")`, held in package-level variables rather than created per call.
- Install the SDK providers and exporters, and name the signals, as `cratis-observability` describes for Go.

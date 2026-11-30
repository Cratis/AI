# Trace existing behavior in a Go application

## Recover the model from code

- `arc-gen -screenplay-out <file.play>` (or `screenplay.out` in a `formatVersion` 2 profile, whose `name` becomes the domain) exports **partial metadata**: command inputs, read models, and their snapshot and observable queries. It lists what it cannot express as comments at the top of the file. The same input always produces the same bytes, and `-check` reports drift from source.
- Enabling the export also enables wire analysis and endpoint verification in the generated adapters and records the file in the artifact manifest, so it changes generated code. When tracing, run it only in a disposable copy and with the owner's approval.

## Not supported in this SDK

- No events, projections, reactors or slices in the export, no embedded event-model explorer, and no `cratis screenplay generate` or `conform` (they read only .NET code). Trace events and their consumers by reading the code; list registered commands and queries from a trusted running host with `cratis arc commands list` and `cratis arc queries list`.

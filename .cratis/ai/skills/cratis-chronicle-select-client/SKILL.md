---
name: cratis-chronicle-select-client
description: Use when selecting a Chronicle dependency for an application or a wire-protocol tool. Not for choosing an HTTP command or query host (use cratis-arc-select-backend-sdk).
compatibility: The chosen language toolchain and access to the intended kernel.
---

# Choose the Chronicle client for the workload

Choose by **which process performs the operation**, not by the language of its caller. If a dispatch screen asks a service to record a shipment, the service needs the client; the screen does not. Domain names here are illustrative.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

## Default: use the application client

1. Identify the service or worker that will append, read, or observe events. Add the application client to that project's dependencies. Let it supply its compatible wire contracts; do not independently override them.
2. Resolve dependencies and compile or load the client entry point. This checks the package selection, not the connection. For connection setup, use `cratis-chronicle-connect-application`.
3. Exercise the **required operation** against the intended kernel in a disposable namespace. For a writer, check the append result; for an observer, verify delivery of a test event. If the operation is rejected, check the client/kernel pairing before deploying.

## Selection catalog

- **Application client** — choose this for event-store operations and live observers; installing message definitions alone does not connect or register a worker.
- **Host integration** — when an existing host owns the client lifecycle, use its supported registration and dependency set rather than starting a second standalone client.
- **Combined Arc and Chronicle dependency** — when Arc owns the host and the application is event-sourced, choose the single combined dependency that brings Arc, its Chronicle integration and the application client; do not add the client separately beside it. Your language reference names that dependency, or states what to use where the SDK has none; host setup is in `cratis-arc-host-application`.
- **Wire contracts** — choose these alone for a tool inspecting or encoding protocol messages. A serialize/decode round trip tests the message shape, not kernel acceptance. Where a language has no application client, the contracts are for offline inspection only; send application work to the owning service.
- **Test support** — the in-process testing dependency belongs in the specification project only, never in the service; selecting and using it is covered by `cratis-specifications-exercise-backend`.
- **Service boundary** — when the calling process has no application SDK or does not own the operation, call the owning service instead of implementing an application client with generated stubs.

---
name: cratis-arc-testing-typescript
description: Use when specifying an Arc Node.js backend through its real command, snapshot query, live query or HTTP pipeline, including when an Arc command appends Chronicle events. Not for direct decisions (use cratis-specifications-test-typescript-behavior), Chronicle-only specs (use cratis-specifications-exercise-backend), or React UI specs (use cratis-specifications-test-application-ui).
license: MIT
---

# Specify an Arc backend pipeline

An in-process scenario exercises Arc's operation pipeline without opening a network listener. Use it to prove binding, authorization, validation, service resolution, execution and the result envelope. A direct call to business logic proves the decision, not that Arc enforces those stages. Keep most decision cases at that smaller boundary.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

## Default path

1. Create a scenario for the declared operation. Pass every artifact it uses, especially validators; an omitted validator can make a success spec pass incorrectly. See Command scenarios in your language reference.
2. Before the first act, register fakes for owned collaborators under the tokens the application requests. Install generated binding metadata if the operation depends on it. Supply trusted context only for caller-specific behavior.
3. Arrange clean state and perform one act per case. Default to per-case setup with resets, especially when a fake or store accumulates state. Share a one-time act only when every case reads the same fixed outcome and none changes the fixture.
4. Assert the relevant pipeline stage, wire-shaped result and consequential side effects or their absence. Cover each authored rejection, not just failure in general. Validation-only still checks handler dependencies and may resolve validator services; prove no provide step, handler, operations or handler-side effects, not zero service use.
5. Dispose the owned scenario and subscription at their fixture boundaries. Run a focused spec and confirm it executes at least one case.

## Choose the smallest scenario

- **Command** — default for a command's authorization, validation, provide step, service calls, operations and response, without HTTP.
- **Snapshot query** — use to prove argument binding, ordering, paging and the result envelope; it does not prove your database's query behavior if you fake the provider.
- **Observable query** — use to prove bounded emissions or a refused subscription, not transport framing or browser behavior.
- **Low-level scenario** — use for low-level definitions or to send HTTP requests through routing, authentication, tenant selection and response serialization. Direct calls skip those ingress steps.
- **In-memory Chronicle command** — use when an Arc command decides from pinned or seeded read state and returns events. This does not prove kernel behavior.
- **In-memory Chronicle query** — use for keyed snapshot lookups on pinned or seeded state, not lists or streaming.
- **Kernel command scenario** — use for aggregates, constraints, concurrency enforcement or real observer processing. For actual snapshot or live queries over that data, build a kernel-backed Arc application; the command helper has no query API. See Kernel-backed queries.

## Arrange and act catalog

- **Artifacts** — select the operation and supply its validators, supporting model types and integrations explicitly; scenarios do not discover files.
- **Singleton registration** — supply a caller-owned instance when the spec inspects a fake's calls.
- **Scoped registration** — use a factory for a dependency shared within one request or subscription scope.
- **Transient registration** — use a factory for an instance per resolution.
- **Builder extension** — add generated metadata or integration wiring before lazy construction on the first act.
- **Trusted principal** — supply identity, roles and authentication state; this tests authorization, not authentication. The authentication handler never runs, so prove it and the 401 or 403 status over HTTP; the SDK reference lists which status applies.
- **Trusted tenant** — select the tenant for a direct call; to test how the tenant is resolved, use HTTP.
- **Correlation and cancellation** — supply known values to verify propagation or termination.
- **Trusted connection metadata** — exercise direct subscription admission with a known peer instead of treating user input as transport identity.
- **Severity threshold** — vary it only to test filtering as a trusted caller. Snapshot calls enforce the normal threshold; direct observable calls use the supplied threshold.
- **Serialization round trip** — retain it to test JSON-shaped data, including concept values; disabling it skips JSON, not wire encoding.
- **Execute** — run a command from an instance or property values through the full pipeline.
- **Validate** — check authorization and validation without executing the command or its operations.
- **Perform** — run a snapshot with named arguments and optional page, page size, sort field and direction.
- **Collect** — read up to a positive emission count by a positive deadline, then close; a finite source may end sooner, and timeout is a failure.
- **Open a session** — for incremental control, inspect the opening rejection, read a current value or consume the single result stream, cancel if needed, and close.
- **Access the server** — inspect registrations or drive host-level behavior when the scenario façade does not expose it.
- **Send a request** — exercise the HTTP pipeline, including its real authentication handler and status codes; an unmatched request yields no response from the in-process dispatcher.
- **Share context** — construct a suite fixture separately from the act; reset mutable state before each act or allocate a fresh fixture.
- **Dispose** — release owned resources; close a borrowed registry yourself.

## Assertion catalog

- **Success or failure** — check overall outcome; pair refusal with the stage and reason that establish it.
- **Valid** — check there is no blocking validation result.
- **Authored validation error** — distinguish an authored rule from unavailable dependencies or a failed validator.
- **Validation member** — pin the failure to the stable field or path.
- **Validation reason** — pin the explicit classification, including dependency, validator, constraint and concurrency failures.
- **Validation message** — match message content only when the wording is itself a contract.
- **Rule failure check** — match an authored reason and optionally member, severity and correlation on a plain result.
- **Authorized or not authorized** — check access independently of validity; for data-dependent denial check the command's denial reason too.
- **Exceptions present or absent** — distinguish execution errors from expected refusals.
- **Executed operation** — check that an operation of the given type completed execution.
- **Compensated operation** — check that an operation of the given type completed compensation, not that a real provider restored state.
- **No operation invocations** — check that no operation was entered, even partially.
- **Indeterminate recovery** — check the recovery status when commitment is uncertain or mixed. Inspect detailed operation outcomes and recovery counts directly when they matter; these are not HTTP response fields.
- **Snapshot result** — assert wire-shaped data, readiness, paging and the status fields that establish the outcome.
- **Observable result** — distinguish an unsuccessful opening result (not just authorization or validation), emitted results and early producer completion. Assert the intended count and contents; a bad registration or an admission failure may throw before there is a result.

## Chronicle catalog

- **Seed history in memory** — supply registered events in order to materialize the state read by the operation. Seeds are not appends in the result; later command appends are not automatically folded back in.
- **Pin a read model** — provide the exact state for a decision instead of exercising the reducer or projection; a pin wins over history for that type, source and tenant.
- **Seed tenant in memory** — use an explicit tenant or set the trusted tenant before arranging state. Tenant selection for a seed or pin is captured at arrangement time.
- **Inspect appended events in memory** — check the recorded events, routing and tenant for the act, or the scenario-wide log for a series of acts. Run acts serially because each act slices the shared log.
- **Connect a kernel fixture** — require a running test kernel, isolate with a fresh store and set an observer-wait budget if needed. Use the exposed store name and store access for integration reads.
- **Seed the kernel** — supply the event source and payload, with route, occurrence, subject or tags when the test needs them. The helper throws if seeding or its observer wait fails.
- **Execute against the kernel** — use the returned command result and appended events. A failed observer wait can give a failed result after commitment; do not infer no append from failure.
- **Inspect a kernel append** — match type and optionally source and payload, or check the returned list for exact count and order. Keep acts serial, keep the helper's default tenant and exclude other writers: it reads the log from a captured sequence, not by command identity.
- **Check a kernel read model** — read once by type and key after successful completion; an optional predicate checks the state. It does not poll.
- **Dispose a kernel fixture** — close the application and connection, but do not expect its store to be deleted.

Keep declaration and host setup in `cratis-arc-declare-command`, `cratis-arc-expose-query`, `cratis-arc-authorize-request` and `cratis-arc-host-application`. Use this skill for Arc pipeline behavior, not standalone Chronicle event, reducer or reactor specs.

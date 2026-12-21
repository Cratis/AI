# Alternate evidence for a running slice

## Contents

- Chronicle MCP
- Arc MCP
- Studio slice intent
- Direct gate evidence
- Screenplay validation and diff
- Stage sandbox evidence

## Chronicle MCP

Check the configured server. Pass `eventStore` to store-level reads, add `namespace` for runtime state, and pass the resolved `eventSequenceId` to position-based reads that accept it. Treat tool failures as unknown. Event and snapshot tools may expose payloads; use position-only reads or ask an authorized operator when content is off limits. See `cratis-chronicle-mcp-inspection` (where installed) for tool selection and authorization.

- `list_event_stores`: discover stores on this server.
- `list_namespaces`: confirm the namespace exists in the selected store.
- `get_tail_sequence_number`: corroborate CLI tail without event bodies; narrow by `eventSourceId` and comma-separated `eventType` IDs.
- `get_events`: corroborate an append with correlation and content; narrow by `eventSourceId`, `eventType`, and inclusive `from`/`to` positions (`to` filters the returned events).
- `explain_causal_trace`: follow one `eventSourceId` through the selected sequence with correlation and causation; optionally filter by `eventType`.
- `list_observers`: locate the observer; `type` filters by `reactor`, `reducer`, `projection`, `external`, `unknown` or `all` (unrecognized filters return the unfiltered list).
- `get_observer`: inspect one observer by `observerId` in the intended sequence.
- `diagnose_observer`: compare positions and unresolved failure evidence for an exact `observerId` and expected sequence without starting recovery.
- `list_failed_partitions`: discover paused keys and positions; narrow by `observerId`.
- `explain_failed_partition`: use `failedPartitionId` from the listing and the observer's sequence to inspect attempts and event context; `precedingCount` bounds preceding events (0–50).
- `list_read_models`: locate the definition and check whether the server can query it.
- `get_read_model_instances`: corroborate stored server-owned state by container name; use zero-based `page` and `pageSize`. Each returned page may omit unreadable instance data; do not treat an omitted row as proof of absence. For client-owned state query the owner.
- `list_projections`: inspect the projection definitions in the selected store when event mapping is suspect.
- `step_projection`: reconstruct one server-owned projection instance event by event using `readModel`, `readModelKey` and the sequence. `maxEvents` limits the history accepted, capped at 500; longer histories are refused after retrieval. Use only for known small histories; this tests mapping, not storage.
- `list_jobs`: locate replay jobs and their progress in the namespace; optional `status` accepts comma-separated job statuses.
- `get_job`: read a known `jobId` in that namespace for status, progress and history, distinguishing not found from a tool failure.
- `get_job_steps`: locate a stalled or failed step by `jobId`; optional `status` filters by comma-separated step statuses.

The event tail and event reads check the Chronicle query result before returning data. A successful tail still says nothing about request identity. Compare positions only in the same scope.

## Arc MCP

Use only if the caller uses the application's MCP surface (C# server). It is a distinct surface, not a catalog of HTTP routes.

- `tools/list`: discover MCP tools visible to the verified caller on the configured capabilities endpoint. Scope, authorizers, availability and configured exposure can hide a tool, so absence does not prove there is no HTTP operation.
- `tools/call`: inspect only a known read/query tool with the original identity and inputs; use its `inputSchema`. Check `isError` and `structuredContent.outcome` before trusting data, even if HTTP succeeded. A stream is not a callable snapshot tool; inspect the application's query route or subscription instead.
- Admission diagnostics: check the capabilities port and configured path first. `401` means no accepted caller; `403` can be origin, insufficient scope or authorizer denial. Check the error and `WWW-Authenticate`, then the command/query outcome for operation-level denial. The Arc MCP call audit correlates admitted tool calls and denials; an unauthenticated `401` has no verified identity to audit.

## Studio slice intent

- `studio_get_structure`: find the relevant modeled container or slice ID when it is unknown.
- `studio_get_event_model`: inspect the selected event model and locate the intended slice ID.
- `studio_export_context`: use `scope: slice` and that `id` to get the command, events, read models, queries, specifications and Screenplay in one artifact. Check `answered` before using `context`. Use broader `feature`, `eventModel` or `domain` scope only for cross-slice dependencies.
- `format` on export: use markdown for compact reading, JSON for structured comparison, YAML for review or TOON when token budget is tight.
- `includeGuidance` on export: turn off when the reader already knows Screenplay and only needs the slice.

Use the export to identify the expected event, key and query, not to establish that the deployed service loaded that model or processed the request.

## Direct gate evidence

On governed work, use the verified caller with `direct:read` and issue access. Supply `repository` (tracked ID or owner/name) and `issue` (Direct ID or provider number). These calls read recorded status; they neither run a gate nor advance work.

- `direct_journey_get`: inspect the current stage, status, drift and timeline if you do not know which gate the issue reached.
- `direct_gate_latest`: read the latest evaluation, ID, time and rule reasons. `Evaluating` and `NotAtGate` are not permission to proceed.
- `direct_evidence_list`: find the references a rule used; use `evaluation` to keep the evidence tied to the gate you inspected.
- `direct_evidence_get`: read metadata for one `kind` and `id` from the list; pass `revision` to pin the exact reference when needed. Neither evidence read includes bodies.
- `subject: merge-decision` on evidence reads: inspect the recorded merge trail rather than a gate assessment; do not pass `evaluation`. No recorded decision does not grant permission.
- `cursor` and `limit` on paged reads: bound the page (1–50) and follow `nextCursor` unchanged with the same subject and evaluation.

## Screenplay validation and diff

When the deployed semantics might differ from the intended model, validate the intended input and compare it with the exact baseline you have evidence was deployed. Neither successful validation nor a structural diff proves a running slice works.

- `cratis screenplay validate <path>`: validate a root `.play` and its imports, or a model directory. Exit `0` passes the selected gate; exit `1` refuses input, scope or gate configuration; exit `5` reports failed validation or rejected options. Diagnostics, not exit alone, identify the difference.
- `--scope <address>`: focus source diagnostics on a module, feature or slice and direct dependents; inspect whole-model counts separately. Do not combine scoped validation with `--executable`.
- `--executable`: check whole-application executable binding in addition to source validity.
- `--target cratis`: with `--executable`, also check target admission in memory; use `--name` only when the application name must be overridden.
- `--no-render-admission`: keep source and binding checks but skip target admission.
- `--check <selection>`: add structural completeness warnings. Repeat or comma-separate `data-bindings`, `input-surfaces`, `field-origins`, `query-keys`, `event-consumers`, `navigation`, `personas`, `purposes`, `privilege`, `enum-pinning`, diagnostic codes or `all`.
- `--warnings-as-errors` (alias `--warnaserror`): make warnings fail the validation gate.
- `--open-questions report|fail`: report modeled open questions or fail the gate on them; separate from compiler warnings.
- `--print-gate`: inspect the effective gate and where values came from, without validating.
- `--no-gate-file`: bypass the model gate only for intentional comparison against explicit settings, not to claim the configured gate passed.
- `cratis screenplay diff <before> <after>`: compare model inputs by persisted identity when compatible, otherwise by address where possible. Exit `0` means a report was emitted even if changed or incomplete; `2` means invalid input or refusal. Read the report.
- `--format text|json` on `diff`: choose the comparison report shape. If also setting `-o`, agree with it (`plain`/`table` for text; `json`/`json-compact` for JSON).
- MCP `diagnostics`: inspect paged diagnostics for the active model; use `checks`, `scope` or document selection to narrow the question.
- MCP `semantic-diff`: compare `before` and `after` selected from a workspace, path or export without rebinding it. Page with `offset`/`limit`, pin `expectedSourceRevision` when checking an observed revision, and opt into `includeAgentExposure` when the question is tool exposure rather than structure.

## Stage sandbox evidence

Use a sandbox of the same model revision to distinguish a modeling or target gap from deployed wiring. It proves only what happened in that sandbox. Use `cratis-stage-run-sandbox` (where installed) to arrange a controlled run, not to modify a running slice while collecting evidence. Published applications intentionally omit sandbox tooling routes.

- `GET /stage/status`: read the session state before testing routes.
- `wait=<seconds>` on `/stage/status`: wait while loading, up to 300 seconds.
- `GET /stage/semantic/admission`: inspect accepted/refused semantic artifacts and specification refusals if the model cannot execute as expected.
- `GET /stage/routes`: find the modeled route and client binding for the slice.
- `GET /stage/scene`: compare the modeled screens with what the sandbox browser actually renders.
- `GET /stage/locales` and `GET /stage/strings/{locale}`: check the available locales and dictionary if the mismatch is localized.
- `GET /openapi/v1.json` or the Scalar UI: compare the sandbox operation contracts.
- `GET /workbench`: inspect Chronicle stores, types, observers and read models in a browser.
- `GET /stage/read-models` and `GET /stage/read-models/{id}`: inspect supported semantic read-model definitions and instances; if the host directs you to Workbench, use that instead.
- `GET /stage/lifecycles`: inspect state-machine or workflow state when the missing outcome is a transition.
- `GET /stage/invocations`: inspect durable ability invocation outcomes; filter by `status` when looking for a stalled invocation.
- `GET /stage/extensions`, `GET /stage/extensions/activation`, `GET /stage/extensions/deliveries`: inspect loaded packages, activation status and inbound delivery evidence when the slice uses an extension.
- Existing specification run report: compare selected cases and outcomes with the missing slice. Requesting a new run with `POST /stage/semantic/specifications/run` executes model specifications; treat it as a separate sandbox run, not a status read.

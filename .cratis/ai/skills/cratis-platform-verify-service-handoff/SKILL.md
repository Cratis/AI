---
name: cratis-platform-verify-service-handoff
description: Use when proving on running services that a fact one Cratis service publishes reaches a different service, on the same Chronicle server or over a federation link, and changes what that service's caller sees, including a promised reply back. Not for a missing result inside one application (use cratis-platform-diagnose-slice), for designing, configuring and testing the published contract, its subscription and its translation rule (use cratis-chronicle-publish-contract), or for replaying and retrying delivery (use cratis-chronicle-cli-operations).
compatibility: Scoped read access to both Chronicle kernels and an authorized caller for each service. For federation, use Chronicle MCP or browser Workbench to inspect event causation.
---

# Verify a cross-service handoff

## Contents

- How a handoff travels
- Choose the route for each direction
- Default path: follow one fact across
- A promised reply
- Where to look when an observation is missing
- Capability catalog
- What the happy path does not prove

A handoff is proved by four observations taken in order on running services. Check each one on its own;
the first one that is missing is where to investigate.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

Python applications use Arc for Python and the Chronicle Python client (`cratis-arc-select-backend-sdk`); this skill has no Python reference, so apply its steps to those APIs and name any gap.

## How a handoff travels

- **Publication is its own event.** The producer records its fact in its event log. Only a public event
  appended to the producer store's `outbox` sequence is published, either by application code or by a
  projection or reducer whose output is that event. An event-log append alone publishes nothing. The
  outbox refuses private event types and the event log refuses public ones.
- **A publishing projection or reducer publishes changes only.** Its output uses its own key as the event
  source ID and carries the input fact's subject, correlation ID, causation and identity. A step that does
  not change its output publishes nothing. A changed definition can require no action, recommend a
  replay, or schedule a policy-permitted replay. Check the evolution decision for the relevant scope and
  verify the actual outbox output: replay can republish, but editing a mapping is not proof of replay or
  republication.
- **The receiver owns the subscription.** A subscription is stored for the receiving (target) event store.
  It names an identifier, the source event store and the selected event types, optionally with a
  named-tag filter or pinned generations. A subscription registered implicitly, from consumers whose event
  contracts name the source store, uses the source store name as its identifier. The kernel keeps it
  across client disconnects.
- **The kernel forwards.** On one Chronicle server, the kernel runs a forwarding observer (type `External`)
  for each subscription in the **source** store, on its `outbox`, with the ID
  `<subscription identifier>-><target store>`. It appends each matching event to the **target** store's
  `inbox-<source store>` sequence and moves past the rest. It delivers a pinned generation when the
  subscription pins one; otherwise the source generation when the target registers it, else the highest
  registered target generation no newer than the source. The inbox copy can therefore have a lower
  generation than the outbox event.
- **Namespaces match by name.** Each target namespace is fed from the source namespace with the same name,
  compared case-insensitively. A subscription never creates a missing source namespace, so nothing flows
  into a namespace the source does not have; a source namespace created later is picked up without a
  restart. A namespace name containing a comma, usually a tenant header sent twice, is never observed.
- **Identity travels, positions do not.** The inbox copy keeps the event source ID, tags, stream metadata,
  subject, occurred time, correlation ID, causation and caused-by identity, and gets its own inbox sequence
  number.
- **The receiver processes its inbox.** Route each consuming observer to the actual inbox, not the
  event log. Arrival in the inbox and processing by the consumer have separate progress.
- **Failures land on the hop that failed.** On one kernel, a refused inbox append or missing compatible
  generation fails the forwarding observer's partition in the source store. A failing receiver handler
  fails its own partition in the target store. Over federation, check the link and also inspect the receiver.
- **Same-kernel history.** A new subscription forwards matching retained outbox history from the start;
  an existing one resumes from its checkpoint. Removing and recreating the same identity can retain
  progress. Neither restores events the source no longer retains.

## Choose the route for each direction

On one kernel, read `inbox-<source store>` in the corresponding target namespace. For a pinned link or
hosted `Pull`, read the inbox named by the receiver's logical source; for hosted `Serve`, use
`inbox-hosted-<subject>` on the acceptor. Verify the actual source and target scopes, subscription and
policies for **each** direction in [Handoff routes and failures](references/routes-and-failures.md).

## Default path: follow one fact across

Names in this example are illustrative; the application's own domain language replaces them. A Clinic
service owns appointment booking and publishes `AppointmentBooked` under a public appointment key. A
separate Reminders service promises to list every booked appointment under that key.

| # | Observation | Where | It proves |
| --- | --- | --- | --- |
| 1 | The producer accepted the command and stored its fact | Producer event log | The fact exists |
| 2 | The outward event has the agreed public type, generation and key | Producer `outbox` | Translation and publication happened |
| 3 | The receiver took in that same event | Receiver inbox for this direction | The event crossed the intended route |
| 4 | The receiver's caller sees the promised result | Receiver's query | The promise is kept |

A producer's command specification cannot prove the real receiver consumed anything, and an inbox copy
cannot prove the receiver's caller sees the result.

**Prepare.** Agree on the stored fact, public contract (including generation and key field), expected
receiver result and delivery deadline. In a disposable integration environment, choose one fresh business
key and an authorized identity per service. Write down how each caller's tenant maps to its service's
host, event store and namespace and how the delivery route maps source to target. The public key, producer
event source ID and receiver's internal key need not be the same. Verify the route above before submitting.

**Scope every read.** Confirm the resolved kernel host, event store, namespace and sequence for that hop.
With CLI pass the destination and scope explicitly and check the resolved target on `--debug` stderr;
with MCP check the server's configured connection and supply that hop's scope; in Workbench check the
connected kernel and selected store/namespace. A failed, unauthorized or ambiguous read is not a missing
event: CLI `events get` can report success with an empty result when the response has no data. Confirm an
ambiguous empty result with the same scoped Chronicle MCP `get_events` read, which rejects an unsuccessful
kernel response. If you cannot establish a successful scoped read, report the boundary as unverified.
Use the event source ID and a recent sequence-local lower bound to narrow fetches; `--to` / `to` only
trims returned rows. When the public key is only in the payload, narrow by type and start position first,
then match the payload key.

1. Query Reminders as the intended reader: the fresh key is absent in a ready, successful response. Submit
   one command to Clinic and require a successful command result. Find the producer's stored fact in its
   event log and record its event source ID, sequence number and correlation ID.
2. Read the producer's `outbox` for the expected public type. Require exactly one row with the agreed
   generation, public key and content. A publishing observer carries the fact's correlation ID; for a
   direct append use the agreed key and correlation fields. Record the outbox event source ID and position.
3. Read the receiver's confirmed inbox for this direction. Match the outbox event by type, event source ID,
   correlation ID, agreed key and expected delivered generation. For federation, use Chronicle MCP
   `explain_causal_trace` for that event source on the target inbox, or the event's details in browser
   Workbench. Require the `Federation` entry's `OriginEventStore`, `SourceSequenceNumber` and
   `LogicalSource` to match the route and outbox event; a matching payload alone can be a seeded copy.
   Record the local inbox position; only the causation position refers to the source outbox.
4. Query Reminders again as the same reader and tenant until the deadline. Require one row for the
   public key with the expected content in a ready, successful response. A receipt, HTTP success or
   unkeyed row count is not the promised result.

Report the first missing or unverified boundary and keep only non-sensitive scopes, IDs, positions and outcomes.

## A promised reply

If Clinic promises its own caller a confirmation, the outward hop is only half the proof. Resolve the
reverse route independently: Reminders' `outbox` → Clinic's receiving inbox, using the actual scopes and
logical source for that direction. A hosted reply can be either `Serve` (read `inbox-hosted-<subject>`
on the acceptor) or `Pull` (read `inbox-<LogicalSource>` on the dialer). Trace the action producing the
reply, its publication (for example, `ReminderScheduled`), and its arrival using the same evidence. Match
it to the request by the public key; a separate handler need not carry the original correlation ID. Query
Clinic as its original caller and tenant. Require the promised state to change from pending to confirmed by
the deadline; a reply in the inbox while the caller still sees pending is not completion.

## Where to look when an observation is missing

Stop at the first missing or unverified observation. Use [Handoff routes and failures](references/routes-and-failures.md)
to choose the failing hop. Do not resend the command or replay shared streams to produce a pass;
use `cratis-chronicle-cli-operations` when authorized recovery is needed.

## Capability catalog

For Chronicle CLI reads, use `--server` for the kernel, `--debug` to verify the resolved target and
`-o json` for structured details. “Kernel” requires no store or namespace; “store” uses `-e|--event-store`
(CLI) or `eventStore` (Chronicle MCP), with no namespace used. “Namespace” adds `-n|--namespace` or
`namespace`. CLI `event-stores list` does not accept `-e` or `-n`; some store-only CLI reads parse `-n`
but ignore it. For sequence reads, pass the actual outbox or inbox rather than relying on the event log.
The catalog is read-only except for submitting the test command and the explicitly marked operations below.

**Scope and event contracts**

- `cratis chronicle event-stores list` / MCP `list_event_stores` (kernel): discover store names.
- `cratis chronicle namespaces list` / MCP `list_namespaces` (store): confirm the intended namespace exists on that kernel.
- `cratis chronicle subscriptions list` (receiver store): find subscription ID, source and event type IDs. It does not show full tag or generation rules; check the actual definition. No Chronicle MCP equivalent.
- `cratis chronicle event-types list` / MCP `list_event_types` (store): find registered IDs, generations, owner and source; check both stores when the inbox generation is in question.
- `cratis chronicle event-types show <type>+<generation>` (store): read the exact registered schema; take the generation from the list. These CLI and MCP tools inspect registrations, not create them.
- MCP `describe_event_type` (store, `eventType`, optional `generation`): inspect registered schema fields; omit the generation only when you want the latest.
- MCP `generate_event_catalog` (namespace, optional `eventType`): connect registered schemas to their consuming observers when the intended handler is unclear.

**Events**

- `cratis chronicle events get` (namespace; `--sequence`, `--from`, `--to`, `--event-source-id`, `--event-type`): read matching rows and use JSON for generation, correlation ID, caused-by and content.
- MCP `get_events` (namespace; `eventSequenceId`, `from`, `to`, `eventSourceId`, `eventType`): read the same event range with a tool error on unsuccessful kernel response. Both readers strip `+generation` from comma-separated type filters; check generation on the returned row.
- `cratis chronicle events tail` (namespace; `--sequence`, `--event-source-id`, `--event-type`): highest matching sequence position, not a count or proof that a particular event arrived.
- MCP `get_tail_sequence_number` (namespace; `eventSequenceId`, `eventSourceId`, `eventType`): same tail; both return the unavailable sentinel `18446744073709551615` on no match. Parse it as an exact unsigned integer, not an offset or count.
- MCP `explain_causal_trace` (namespace; `eventSourceId`, `eventSequenceId`, optional comma-separated `eventType` IDs): ordered history for one event source, including caused-by and causation. Use it for federation provenance, which CLI event JSON omits.

**Observers**

- `cratis chronicle observers list` / MCP `list_observers` (namespace; CLI `-t|--type`, MCP `type`): discover observer IDs and states; filter by `reactor`, `reducer`, `projection`, `external` (same-kernel forwarder) or `unknown`, or use `all` to find IDs before narrowing.
- `cratis chronicle observers show <observer> --sequence <sequence>` (namespace): inspect type, owner, state, next and last handled positions and subscription; pass the observed outbox or inbox to avoid confusing hops.
- MCP `get_observer` (namespace; `observerId`, `eventSequenceId`): read observer details for the same observed sequence.
- MCP `diagnose_observer` (namespace; `observerId`, `eventSequenceId`): one read of state, positions and unresolved failed partitions; not a proof of progress.
- `cratis chronicle diagnose` (namespace): health check; nonzero for unreachable server, incomplete checks, quarantined observers or failed partitions. Use repeatable `--require-observer <observer>` with explicit `--event-store` and `--namespace` to also require each named observer to be active or replaying. `--watch` repeats the text report, `--interval` sets seconds between checks, `--all-namespaces` and `--all-event-stores` widen the scope. Health is not delivery.
- `cratis chronicle recommendations list` (namespace): look for recommended replay after a definition change; a recommendation is not an executed replay.

**Failures**

- `cratis chronicle failed-partitions list` (namespace; `--observer`) / MCP `list_failed_partitions` (namespace; `observerId`): find paused keys and their failing positions; MCP includes the failure ID and latest reason.
- `cratis chronicle failed-partitions show <observer> <partition>` (namespace): inspect attempts, not the event; `--detailed` expands text diagnostics. If needed, separately read the failing position in the observer's sequence with `events get`.
- MCP `explain_failed_partition` (namespace; `failedPartitionId`, matching `eventSequenceId`, optional `precedingCount`): latest attempt and, when available, the failed event and preceding context. Check the returned status before assuming the event was read.

**Receiver state and the caller's view**

- `cratis chronicle read-models list` / MCP `list_read_models` (store): discover identifiers and ownership; MCP marks client-owned models as not `queryable`. Inspect client-owned state through its application.
- `cratis chronicle read-models get <read-model> <key>` (namespace; `--sequence`): inspect one instance after the consumer handles the inbox event; pass its inbox for a projection computed on demand.
- `cratis chronicle read-models instances <read-model>` (namespace; `--page`, `--page-size`) / MCP `get_read_model_instances` (namespace; `readModel`, `page`, `pageSize`): page stored instances when the internal key is unknown.
- `cratis chronicle read-models snapshots <read-model> <key>` (namespace; `--sequence`): inspect available historical snapshots with contributing events, not the current caller-facing view.
- `cratis chronicle read-models occurrences <read-model-type>` (namespace; `--generation`): inspect observer occurrences and their storage/revert containers when investigating replay or historical materialization.
- `cratis arc commands list --url <application>`: find the producer's command route if Arc introspection is exposed.
- `cratis arc queries list --url <application>`: find the receiver's query route if Arc introspection is exposed.
- Application command result: for Arc, require authorization, validation and no exceptions; keep the request correlation ID when returned. Only submit the planned test command once.
- Application query result: require a ready, successful result; pending, timeout and authorization failure are not empty data.
- Arc MCP `tools/list` (C# backend): when enabled, discover tools available to the intended caller and their `inputSchema`; this is the application's server, not Chronicle MCP.
- Arc MCP `tools/call`: pass the catalog name and arguments matching the schema. Check the MCP error and the command/query tool's `outcome.isSuccess` in `structuredContent`; read successful query `data` or the command's `response`. Transport success alone is not the application outcome.

**Federation evidence**

- Browser Workbench event details: inspect stored event context and causation on the resolved inbox.
- Workbench Federation binding view: inspect state, last consumed source position, remote tail, lag and last error on the pinned receiver.
- Workbench Federation grant view: inspect last pull, delivered events/bytes and throttling on the pinned producer.
- Hosted subject policy and live link reads (C# client): inspect each direction's policy, inbound state, traffic and lag; see Hosted federation in your language reference. Operational counters are not event proof.
- Direct environment connection panel: when Direct owns hosted enrollment, use its status and last error to orient the investigation. A connected status does not prove an event arrived; verify it in Chronicle.
- OpenTelemetry meter `Cratis.Chronicle.Federation`: check producer delivery, bytes, throttle/deny/protected skips and consumer pull, append, skip and error metrics when diagnosing a link. Correlate with a real inbox row.

**Off the verification path (state-changing)**

- `cratis chronicle subscriptions add` and `remove`, changing event registrations or federation policy, and observer mutations alter delivery. Use `cratis-chronicle-publish-contract` for configuration and `cratis-chronicle-cli-operations` for authorized recovery.
- `cratis chronicle observers clear-quarantine` clears observer quarantine; `clear-partition-quarantine` is separate. Neither is a verification step.

## What the happy path does not prove

Record which installation enables consumption and who can see the public fields. Identify the person the
data concerns independently of the producer's event source ID and the receiver's key. Agree how the
receiver handles a replay, a duplicate, a republication after the producer changes a publishing
projection or reducer, and an out-of-order correction, and verify each of those separately when it is
part of the contract.

A pure translation rule needs no running services: supply one example input and check the output, as
`cratis-chronicle-publish-contract` teaches. Stage seeded inbox facts prove behavior **after** arrival;
local outbox publication proves the publishing rule, not transport. Use `cratis-screenplay-streams-and-consistency`
for the model-level proof boundary and reserve this live check for the delivery promise.

---
name: cratis-chronicle-inspect-observer
description: Use when an accepted event appears not to have reached a known Chronicle observer, to distinguish lag from failure, retry a partition, clear quarantine, request replay, or track and control Chronicle jobs through a supported client or operator tool. Not for an unknown failing boundary.
compatibility: Diagnostics access and authorization for any mutation in the affected store and namespace.
---

# Locate the first missing delivery

An observer consumes selected event types from an event sequence. Its checkpoint describes progress through that sequence, not the outcome of every partition. An append receipt establishes acceptance, not delivery. If the stale result has not been traced to an observer, start with `cratis-platform-diagnose-slice` instead.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

For authorized recovery, use the client reference if it covers the operation; otherwise use the CLI or Workbench. Fix the cause before retrying. Confirm progress for the same partition afterwards; acknowledgement is not delivery.

## Default inspection

1. Start from the accepted event: record store, namespace, sequence, actual position, event type and source ID. Identify the expected observer and its partition key; do not assume that every observer partitions by source ID.
2. List registrations in that store and namespace. Match the observer ID **and sequence**. A successful list without the observer calls for checking scope and registration, not waiting for catch-up. A failed read does not establish absence.
3. Compare its **last handled** actual position to the accepted position. Ignore reserved positions, not zero. A smaller position can indicate lag; confirm the observer handles this event type. A position at or beyond the write does not establish that this partition succeeded.
4. Read failed partitions for that observer and match the partition. Check the attempt position and time. A returned record is usually unresolved, but honor a reported resolved flag. It is usually a failure; a deferred partition (such as a webhook waiting out its target) can have no failed attempt. Chronicle normally deletes the record once the partition recovers or the observer is fast-forwarded past it, so there is no resolved history to read. An empty result means only that this lookup found no matching record, not recovery or delivery.
5. Report scope, observer, running state, actual positions, partition and last relevant failure category without payloads, raw messages or stacks. If progress has reached the event without a matching failure, verify the expected persisted result or external effect separately. Stop before changing state.

## Inspection catalog

- **List observers** to distinguish missing registration from a registered observer with no progress; use ID, sequence and observer type to identify it.
- **Inspect one observer** when a live subscription matters; a list row without subscription data is not evidence of disconnection.
- **Owner and subscribed event types** identify where handling runs and whether this event type and generation should reach it.
- **Running state** distinguishes active, suspended, replaying, disconnected, quarantined and unknown; use the state-change time when available to correlate a transition with the incident.
- **Last handled, next expected and sequence tail** answer different questions: compare actual positions only within the same sequence. The next position is not a completed delivery.
- **Lag measurement**, where the SDK offers it, reports tail minus last handled per observer; it summarises the same positions and is no substitute for the partition check.
- **Handled count** is an approximate diagnostic, not bookkeeping: it can lag or drift from the events actually handled and can over-count after an ambiguous storage acknowledgement. The server never uses it to decide delivery, catch-up or replay; those use sequence positions. Never use it for billing or as proof of completion or delivery: judge progress from positions and failed partitions, and count business outcomes from records the application writes. **Replayability** describes policy, not whether a replay has run.
- **Observer-scoped failures** identify affected partitions; list failures across the namespace only to investigate an incident spanning observers.
- **Failure record ID, observer ID and partition** identify a partition record: a failure or a deferral. Deferring adds no attempt, but earlier attempts remain. A reported resolved flag means the record is no longer outstanding. Partition quarantine is a separate flag; an unavailable flag does not mean false.
- **Attempt history** gives time, sequence position, messages and stack for private diagnosis. Where classified, handling means subscriber rejection, timeout means no timely reply, disconnected means no subscriber at delivery, and unknown supplies no cause.
- **Registration wait**, on the process that registers the observer, tells whether its definitions reached the server; it does not show that the observer is subscribed or caught up.
- **Append-completion wait**, for a write already accepted, asks the server to wait within a time budget until observers on the write's sequence reach its position or record a failed partition. The SDKs differ in what it needs (the original append result or a known accepted position), whether it narrows to the appended event types, and whether a timeout returns outstanding observers or only an error: check Append-completion wait in your language reference before relying on it. Success is also reported when no observer matches, so it proves neither registration nor handling by the expected observer; a reported failed partition can predate this write; a timeout without a recorded failure is inconclusive. Never append again to obtain a result.
- **Webhook definitions** show a webhook's sequence, event types, active flag and replay policy; they are store-wide definitions, not live subscriptions or delivery evidence.
- **Job list, individual job and steps** distinguish an actual catch-up or rebuild from a recommendation; a missing job is not proof of completion. The job's type names the operation: `CatchUpObserver` (an observer behind its sequence catching up), `ReplayObserver` (a full rebuild), `ReplayObserverPartition` (one partition rebuilt) and `RetryFailedPartition` (a failed partition retried). Jobs are scoped to an event store and namespace. Read status together with progress (total, successful, failed and stopped steps): a job has concluded only as `CompletedSuccessfully`, `CompletedWithFailures` or `Failed`, and the second still needs investigation; `Stopped` is paused and can be resumed.
- **Open alert incidents**, where the SDK or the kernel's query API offers them, show what the kernel currently holds open for an observer: conditions such as a partition that keeps failing (`partition-failing`), one whose retries are exhausted (`partition-retries-exhausted`) or a quarantined observer (`observer-quarantined`), each with a severity. Always name the affected event store. Read the view's status first: only `Ready` makes an empty result mean no open incidents; `CatchingUp` and `Degraded` results can be partial or stale. Incidents describe current state, not a history of every failure, and the kernel sends no notification itself.
- **Workbench** provides the read-only alternative: select the store and namespace, inspect Observers and Failed partitions, then correlate the position in Sequences. From a terminal, `cratis-chronicle-cli-operations` covers the same reads (`failed-partitions list` and `failed-partitions show`); through an MCP connection, `cratis-chronicle-mcp-inspection` does (`list_observers`, `diagnose_observer`).
- **Local attempt summary**: with Node available, run `node scripts/summarize-failure.mjs <attempts.json>` from the skill directory on a JSON array of attempts with `sequenceNumber` and `kind`; use the emitted position/category pairs only on success.

## When the definition changed

Compare the deployed definition to the stored one before interpreting old read models. For projections and reducers, `observers.definitionEvolution` determines what happens to history:

| Classification | Automatic (default) | PartialOnly | Manual |
| --- | --- | --- | --- |
| Added event types have no history | No action | No action | No action |
| For each affected source, all newly consumed reducer events follow its previously consumed events | Replay new types for affected sources | Same partial replay | Recommend partial replay |
| Projection needs historical backfill; reducer history is interleaved; mapping, key, filter, join, child structure or reducer implementation changes require a rebuild | Full replay | Recommend full replay | Recommend full replay |

Global projections receive a recommendation rather than an automatic rebuild. For reactors and webhooks, the separate `replayOnDefinitionChange` switch governs automatic replay; it is off by default. A recommendation is not a job, and a completed rebuild does not undo an external effect.

Retry, quarantine clearance, replay, fast-forward, failure deletion, observer removal and job changes are **not inspection**. Fast-forward skips work; retry or replay may repeat effects. Hand the evidence to the operator before choosing a repair.

Inspect any returned outcome: a call that completes is not a repair that happened. Stopping a job is refused when the job is not found, has failed or completed, is not running or could not be saved; a resume is refused only as not taken forward, and resuming a completed job whose record is still kept reports acceptance; the delete command refuses completed and failed jobs, but retention cleanup can still remove them. Observer removal applies to the whole event store, not one namespace. A reactor or reducer is refused while it runs or has a subscribed client in any namespace. A projection is refused while it is kernel-owned or a connected client is tracked as declaring it; an active kernel subscription alone does not block it, and older clients that send no connection identifier are not tracked. Removal deletes the observer's bookkeeping and leaves read-model data in place. Removal is not a reset: an observer registered again afterwards is treated as new and follows its initial-position policy, usually the beginning, but the tail for a reactor configured to start at the tail.

<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Recovery outcomes and namespace comparison

## Contents

- Check a release before deploying it
- Jobs: acceptance is not completed removal
- Retry all failed partitions
- Replay an observer
- Rebuild a constraint index or skip an observer backlog
- Recover a quarantined partition
- Inspect or repair a closed scope
- Compare a model with live metadata

## Check a release before deploying it

`cratis chronicle check-release --release <file> -e <store> -o json` is a
read-only gate to run before publishing or deploying. Nothing is registered,
repaired or appended. The release file states the release's own facts; the CLI
infers nothing from version numbers.

| Field in the release file | Required | Meaning |
| --- | --- | --- |
| `release` | yes | Name of the release, such as its tag |
| `client.type`, `client.version`, `client.protocolVersion` | yes | What the release identifies as when it connects |
| `descriptorSet` | yes | The release's wire-contract descriptor set as base64, taken from the contracts artifact the release ships |
| `eventTypes` | yes | The registrations the release would make: each entry has `type` (`id`, `generation`) and `schema` (a JSON schema as a string). May be empty |
| `minimumKernelVersion` | no | Oldest kernel the release supports |
| `repository`, `component`, `environment` | no | Provenance shown in the report |

With `-o json` the command prints one `cratis.compat/v1` document with an overall
`verdict` and exactly three `checks`, each with `expected`, `actual`, `verdict`
and an `action` when not compatible:

| Check | Compatible when |
| --- | --- |
| `chronicle-kernel` | The server version is at least `minimumKernelVersion` |
| `chronicle-contracts` | The server accepts the descriptor set and client identity |
| `event-schemas` | The server accepted every event type registration |

A check that could not be answered is `unknown`, never `compatible`. The
overall verdict is `incompatible` if any check is, else `unknown` if any is.

| Exit | Meaning |
| --- | --- |
| 0 | Compatible |
| 5 | Incompatible, or the release file or options are invalid |
| 3 | Unknown: a check could not be answered or the server reported an error |
| 2 | Server unreachable |
| 4 | Credentials refused or login expired |

Gate the pipeline on non-zero. Do not add `continue-on-error` or dispatch
around a held release: find each check that is not compatible in the report,
resolve its `action`, and rerun; the CLI neither retries nor remediates. The
result is a snapshot of the server at `production.readAt` for the selected event
store only, not a reservation: the server can change between the check and the
deploy. For an incompatible `event-schemas` check, make
the schema backward compatible or add a generation with a migration; do not
disable schema validation. Pass the connection string through the environment,
never in the script text.

## Jobs: acceptance is not completed removal

Run the [write preflight](command-effects.md#preflight-for-a-write) before any command below that
changes the store. A prompt or `--yes` is not authority to mutate a live store.

`chronicle jobs stop` and `resume` report kernel refusals and exit nonzero. The terminal Workbench also reports refusals.
Inspect the job again; resume can be refused for missing, concluded, unpersisted
or otherwise unresumable work. Do not repeat it without understanding the reason.

`cratis chronicle jobs delete <JOB_ID>` is destructive
and irreversible: retained job state is removed. Before confirmation it names
the store, namespace and job id. An invalid GUID, declined/unavailable prompt,
server refusal, authorization failure or server error is nonzero. `--yes` skips
only the local prompt; the server still authorizes and decides. Exit zero and
"deletion requested" are **not** proof of completed removal. Capture the relevant
pre-state first and inspect again after an authorized deletion. This is not a
terminal Workbench key or permission to delete every retained job.

## Retry all failed partitions

`cratis chronicle observers retry-failed-partitions <OBSERVER_ID>` starts
server-owned bounded-batch recovery and reports how many partitions were failed;
it does not wait for all handlers to succeed. Inspect failures first, fix their
cause, authorize the observer-wide target, then re-read state after the request.
Do not mistake this for a client loop of one-partition requests or a guarantee
that quarantines were cleared.

## Replay an observer

`chronicle observers replay <observer>` is a confirmed, destructive rebuild of everything the observer produced, from the first event; reactors repeat their side effects. Acceptance starts the replay; follow it with `observers show` and `jobs list`.

A subscription observer forwards a producer store's `outbox` sequence to a consumer store; its id has the form `<subscription-id>-><consumer-store>`. Replaying it forwards the retained outbox events again and may append duplicate events to the consumer's inbox. Get explicit approval for that duplicate delivery, separate from approval of the replay, and then:

- Name the producer store and namespace with `-e` and `-n` on the command line; context defaults do not count, and without them the command exits 5 before connecting.
- When the id or `--sequence outbox` shows up front that it is a subscription observer, the confirmation prompt carries the duplicate-delivery warning; `--yes` confirms it non-interactively.
- When the CLI only learns after connecting that the observer reads the outbox, it cannot prompt again: without `--yes` it exits 5 and suggests re-running with `--sequence outbox` to see the warning, or with `--yes` to confirm it. Prefer `--sequence outbox` so the person approving sees the warning.

## Rebuild a constraint index or skip an observer backlog

`chronicle constraints reindex` is a confirmed, destructive administrator operation. Specify the affected sequence (`--event-sequence`) and positional constraint names; omitting names rebuilds all applicable unique and closing indexes for that sequence. Governed appends can be refused during the rebuild; retry those appends unchanged afterward. Use `--wait` to check for successful completion. Canceling the wait does not cancel the server job. Capture its ID and inspect the actual outcome.

`chronicle observers fast-forward` skips unhandled events and discards failed partitions but keeps existing state. Choose it only when losing those effects is explicitly acceptable; use replay for an authorized rebuild. Acceptance may precede completion; check `observers show` afterward.

## Recover a quarantined partition

Fix the handler before authorizing a retry. `observers clear-quarantine` affects the observer only. `observers clear-partition-quarantine <observer> <partition>` resets the partition retry budget and retries unless `--no-retry` is given. `retry-partition` refuses a quarantined or nonfailed partition. Check attempts and progress after acceptance; replay and retry can repeat side effects.

## Inspect or repair a closed scope

`cratis chronicle streams closed list` is read-only and lists exact scope
dimensions, origin, owner constraint, sequence number and closing time. Filter by
event source id/type and event stream type/id; do not select a repair from a
partial dimension match.

`cratis chronicle streams closed reopen --reason <text>` is a confirmed,
mutating repair of **one exact** mistaken manual close. Supply the scope flags
shown by the installed help/catalog and a non-empty reason. It needs an
authenticated principal with a subject. The kernel records actor
and reason in `StreamScopeReopened` and refuses a closure owned by a closing
event (`ClosedByEvent`). Use the modeled reopening event for that closure. `--yes` skips confirmation, not that ownership check. Other
closures covering the same stream can still refuse appends afterwards; list them again. Never turn this into
a way around a modeled closure or reopen broad scopes speculatively.

## Compare a model with live metadata

`cratis screenplay conform-namespace <model> --event-store <store> --namespace <ns>` is a read-only comparison, not model authoring, rendering or state repair. `--sequence <id>` observes a sequence other than the event log.
It compares registered event types, producing commands/reactors and observers
with the model, scanning metadata up to the tail captured at start. The default
`--max-events` is `100000`; `--from`/`--to` bound a range. A partial scan stays
partial; without `--fail-on-drift` a drift report need not fail the command.

Authorization failure exits 4 (`authentication_error`); Ctrl+C between pages exits 8 (`inconclusive`). Event attribution requires command causation. Chronicle's metadata API still transmits event source
ids and subjects; the CLI drops them without persisting them. Do not claim they
never cross the connection. It does not request payloads or command values.
Redact the report before sharing it, and do not treat an incomplete or cancelled
comparison as evidence of conformance.

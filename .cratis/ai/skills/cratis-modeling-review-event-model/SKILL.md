---
name: cratis-modeling-review-event-model
description: Use when critiquing an existing event model or its implementation (a sketch, code, a Screenplay model or a running Chronicle store) for event-modeling and event-sourcing mistakes, and reporting consequence-ranked findings without changing anything. Not for designing slices or tracing the impact of a changed rule (use cratis-modeling-design-event-model), reconstructing what existing code does (cratis-modeling-trace-existing-behavior) or deciding whether a Screenplay revision is accepted (cratis-screenplay-accept-model).
---

# Review an event model or its implementation

## Contents

- How a review works
- When to use it
- Default path
- Report findings
- Judgment rules
- Capability catalog

## How a review works

A review asks whether the recorded facts, the histories they are appended to and the consumers that read them deliver the outcomes the owner agreed, and how a concrete failure could occur. It is read-only. Findings are evidence and recommendations; the owner decides, and the task that owns the element makes the change.

Each kind of evidence proves only what it shows:

| Evidence | Lets you check | Cannot show |
| --- | --- | --- |
| Sketch or timeline | Fact meaning, addressing, value origin, decision boundaries | Enforcement, retries, stored identity |
| Agreed example with code | Also where rules are enforced, how facts are appended and how effects are delivered | What the stored history actually contains |
| Screenplay model | Also mechanical evidence: source checks, smells, assertion gaps, lineage, contract changes | Behavior of the code built from it |
| Read access to a running Chronicle store | Also the actual history: repeats, volume, stored event type and observer ids | Intent, or why a fact was recorded |

Runtime behavior a reviewer relies on:

- **Facts are immutable and views are rebuilt from them.** A projection or reducer rebuilds its read model by processing the history again, so anything a view mapping does runs again on rebuild.
- **Observers keep a position under a stored id.** A reactor, reducer or projection with a new id is a new observer. By default it catches up from the start of its sequence as ordinary delivery, not replay; a reactor can instead be marked start-at-tail for its first registration. Default observer ids are derived from the type or module name, so a rename or move changes them unless the id is pinned (`cratis-chronicle-react-to-fact`).
- **Replay is not recovery.** Replay (observer rewind, redaction or revision) re-delivers history, and a once-only marking skips handlers only during replay. Recovery of a failed partition re-delivers as ordinary observation, so a handler can run again after its side effect completed. A delivery identity stays the same across these re-deliveries; nothing provides exactly-once execution.
- **Event types are stored by id and generation.** Whether renaming a type changes its stored id depends on the SDK's default id rule (`cratis-chronicle-record-event`); an explicit id never changes with a rename. Appended events keep the id and generation they were stored under.
- **Only an append-time guard makes a decision safe.** An append guard over the decision's reads, or a kernel constraint, refuses a competing change at commit. A preflight read alone does not. The default optimistic check also skips the first append into a scope (the first event for a new event source, or the first with a new event source type, stream type or stream id) unless the application or that append opts into the first-append check.
- **Aggregations see events, not transitions.** A counter or other event-driven aggregate applies every event it receives; a duplicate "added" or "closed" drifts it, and rebuilding reproduces the drift.

## When to use it

Use it when there is something to critique: a sketch, an agreed example with code, a Screenplay model or a store with recorded history.

- Nothing to review yet, or designing a slice or the impact of a changed rule: use `cratis-modeling-design-event-model`.
- Reconstructing what existing code or a shipped system does, rather than judging it: use `cratis-modeling-trace-existing-behavior`.
- Deciding whether a Screenplay model revision is accepted for implementation: use `cratis-screenplay-accept-model`. A review can inform acceptance but never confers it.
- Designing Screenplay streams and their consistency rules: use `cratis-screenplay-streams-and-consistency`.
- An accepted event appears not to reach a known observer: use `cratis-chronicle-inspect-observer`.
- Gating a release or deployment against a live store: use `cratis-chronicle-cli-operations`.

## Default path

Names in this skill are illustrative: a training provider registers attendees, enrolls them on courses with a limited number of seats and sends a welcome email.

1. **Pin the subject.** Choose one outcome that matters to a caller, such as "the coordinator registers Ada and sees her in the Attendees list". Record the exact revision examined: commit, model revision, or event store and namespace. Done when the outcome and revision are written at the top of the report.
2. **Collect the minimum chain.** Identify only the command or trigger, its decision inputs, the appended fact with the event source it is appended to, the consumers (views, reactions) and any external effect needed to explain the outcome. Done when each link names a concrete element, or is marked unknown.
3. **Gather mechanical evidence that is available, read-only.** For a Screenplay model, run the scoped source check, `find-modeling-smells` and `find-assertion-gaps`, and trace the lineage of any value whose origin is in doubt. With store access, read one representative stream's events. Treat tool output as prompts for questions, not findings. Done when each tool has returned a result or is recorded as not run, with the reason.
4. **Ask the review questions in catalog order:** what the fact tells its consumers; whose history changes; whether the slice can deliver its promise; where the decision is enforced; what happens on rebuild or retry; whether stored history keeps its meaning; whether the log holds only facts. With only a sketch, skip the runtime questions. Done when every question group is marked examined, skipped or not applicable.
5. **Confirm each candidate.** Keep it only when an agreed outcome fails or you can state a concrete failure sequence. When intent, guard or destination is unknown, ask the one question that would settle it. Done when every candidate is kept, dropped or turned into one open question.
6. **Report** findings in order of consequence (see Report findings), and name what was not examined.
7. **Stop.** Make no changes, because a review informs the owner's decision rather than making it. Where evidence is missing, recommend a contrasting executable example. Obtain approval before implementing it or running anything that mutates a model or store.

## Report findings

Give each finding a title naming the affected element and the failure. Then state what was observed, what is inferred, which agreed outcome fails or how the failure occurs, the smallest correction and the skill that owns it.

> **RegisterAttendee: blank name accepted.** Observed: the agreed example requires refusal with no append, but the server response and the attendee's history show a blank name accepted and recorded. The form blocks submission, so only callers outside the form are affected. Correction: keep the form feedback and enforce the name rule on the server command (`cratis-arc-validate-command`).

When nothing consequential emerges, report "no findings in the examined path" and list what was not examined.

## Judgment rules

- A suspicious name alone is not a finding. An `…Updated` event can be a precise correction; ask what its consumers must tell apart.
- Smells and completeness warnings are questions. Identical syntax does not prove identical business meaning.
- Separate observed results from inference. Do not report a race until you have located the guard actually applied, or asked which guard covers the decision.
- An empty handler is not evidence of missing validation. Inspect the command's whole execute path, including its validators.
- Several actions on one screen, or alternatives that select only one command, do not imply partial execution.
- Similar symptoms do not establish a common cause.
- A recommended contrasting example is a recommendation, not a requirement for finishing the review.

## Capability catalog

### Model questions

Read [model findings](references/model-findings.md) for the failure, the evidence that settles it and the correction.

| Question | Finding when | Owning skill |
| --- | --- | --- |
| Business act or generic change | Consumers must compare snapshots to tell, for example, a registration from a spelling correction | `cratis-modeling-design-event-model` |
| Request or result | A fact is recorded for a request whether or not it succeeded | `cratis-chronicle-record-event` |
| Derived value recorded as a fact | A total derivable from other facts is stored separately and can disagree | `cratis-chronicle-project-view` |
| Entity copy instead of fact data | The whole entity is serialized on each change, or a payload id repeats the append address | `cratis-chronicle-record-event` |
| Collection used as one history | All instances share one event source id only so they can be listed | `cratis-chronicle-record-event` |
| Reference mistaken for a destination | A decision relies on facts that were never appended to the history it reads | `cratis-chronicle-protect-decision` |
| Missing value origin | A promised value has no input, trusted context, prior fact or agreed derivation | `cratis-modeling-design-event-model` |
| Observation mistaken for follow-up | Seeing an external fact is counted as proof that a local effect happened | `cratis-modeling-design-event-model` |
| Whose decision | Cases with different actors or intents share one command and so share its rights | `cratis-modeling-design-event-model` |
| One promise, independent requests | One all-or-nothing outcome is split across separate commits | `cratis-modeling-design-event-model` |
| Unread or duplicated payload | A property nothing reads, identical property sets produced by different commands, or wide fan-out or fan-in | `cratis-modeling-design-event-model` |

### Implementation questions

Read [implementation findings](references/implementation-findings.md) for each failure sequence and correction.

| Question | Finding when | Owning skill |
| --- | --- | --- |
| Only the form refuses | The server accepts input that the agreed example refuses | `cratis-arc-validate-command` |
| Unguarded decision read | The read that decides is not covered by an append-time guard, so a competing change slips through | `cratis-chronicle-protect-decision` |
| First append into a scope unchecked | A decision opens a new event source or stream and relies on the default optimistic check, which does not check that append | `cratis-chronicle-protect-decision` |
| Uniqueness or lifecycle end checked before append | A preflight lookup stands in for a unique or one-per-lifecycle constraint, or for closing the stream when the lifecycle ends | `cratis-chronicle-constrain-append` |
| Side effect in a view | A projection or reducer mapping calls an external service, so a rebuild repeats it | `cratis-chronicle-project-view`, `cratis-chronicle-react-to-fact` |
| Retry repeats an effect | An effect is not keyed by a stable delivery identity, or relies on once-only marking to stop recovery | `cratis-chronicle-react-to-fact` |
| New observer repeats history | A reactor's stored id changed through a rename, so a new observer catches up and repeats side effects | `cratis-chronicle-react-to-fact` |
| Stored event identity changed or reused | A rename changes the stored event type id, or an old id is reused for a different fact | `cratis-chronicle-evolve-event` |
| Stored shape changed in place | A stored generation's schema changes without a new generation | `cratis-chronicle-evolve-event` |
| Deletion offered as undo or erasure | A business reversal, a mistaken record or a privacy request is handled by removing history or hiding a row | `cratis-chronicle-record-event`, `cratis-chronicle-protect-personal-data` |
| Counter fed by non-transitions | The producing command appends "added" or "closed" when nothing changed | `cratis-chronicle-project-view` |

In the C# Arc backend, decision reads are also governed by Arc read protection, set per project or per command: `On` (the default) guards eligible reads, `Measure` only observes and `Off` disables it; a read marked unprotected is advisory only. In a Screenplay model, view reads are protected only under the application-root `command reads protected` declaration. Check these before reporting an unguarded read.

### Event-log hygiene questions

Read [event-log hygiene](references/event-log-hygiene.md) when the log is large, a counter drifts, or commands are fed by webhooks, polls, sweeps, retries or classifiers.

| Question | Finding when |
| --- | --- |
| Non-facts in the log | Ticks, heartbeats, trigger signals, freshness timestamps, telemetry, non-answers or retry bookkeeping are appended as events |
| Repeats from observation commands | The same observation appended twice in a row on one stream |
| Change names that do not change | A `…Changed` event can be appended with nothing changed, or one broad event restates several facts |
| Volume above budget | Measured events per lifecycle or per day far exceed what the modeled facts explain |

### Resilience review

Use this off-path review only when the question is what still works when a dependency or business condition changes. Run the [read-only resilience review](references/resilience-review.md).

### Screenplay evidence

All read-only. Rows marked MCP are tools of the `screenplay` MCP server; connecting it is covered by `cratis-screenplay-onboard-workspace`.

| Command or tool | Use when |
| --- | --- |
| `screenplay <root> --scope <Module>[.<Feature>[.<Slice>]] --warnaserror` | Source-check the examined part; whole-application counts are still reported |
| `--check <name>[,<name>]` or `--check all` | Opt-in completeness warnings, run only on an error-free model: `field-origins` (unsupplied view fields), `event-consumers` (events nothing consumes), `query-keys`, `data-bindings`, `input-surfaces`, `navigation`, `personas`, `privilege`, `purposes`, `enum-pinning` |
| `--open-questions report` or `--open-questions fail` | List or gate on the owner's open model questions |
| `screenplay test <root> [--filter <specification address>] [--format json]` | Run the model's specifications; `unsupported` is not a pass |
| `screenplay lineage <address> [<root>] [--direction upstream\|downstream\|both] [--format text\|json]` | See where a property's value comes from and where it goes |
| `screenplay diff <before> <after> [--format json]` | Compare two revisions; event changes that break stored events are marked `[contract-breaking]` |
| `screenplay baseline check <root>` | Confirm admitted released event revisions are unchanged |
| MCP `find-modeling-smells` | Information-level questions, never verdicts; thresholds `eventFanOutThreshold` and `propertyFanInThreshold` accept 1 to 200 |
| MCP `find-assertion-gaps` | Slices without a specification that declares a `then` assertion |
| MCP `find-specification-obligations` | Per-declaration obligations, met or unmet; met means a matching specification exists, not that it passes |
| MCP `run-specifications` | MCP form of `screenplay test` |
| MCP `list-release-baseline` | Admitted event revisions, each unchanged, changed (with the first differing stored path) or missing |
| MCP `list-model-notes` | The owner's committed questions, tasks and notes, open by default, by scope or anchor |
| MCP `processing-record` | Per-purpose personal-data inventory with protection mappings and erasure conflicts, when reviewing erasure or privacy |
| MCP `trace-lineage` | Paged form of `screenplay lineage` |
| MCP `diagnostics` with `checks` | The same completeness checks from the MCP server |
| MCP `semantic-diff` | Structural comparison of two revisions without rebinding the workspace |

`find-modeling-smells` rules:

| Rule | Prompted by |
| --- | --- |
| `SMELL001` | Event name ending in `Updated`, `Changed`, `Edited`, `Saved`, `Modified`, `Deleted`, `Synced` or `Received` |
| `SMELL002` | Command name starting with the word `Update`, `Edit`, `Save`, `Set`, `Manage`, `Get`, `Load` or `Fetch` |
| `SMELL003` | Event with the same nonempty property set as an event produced by a different command |
| `SMELL004` | Command producing more distinct events than `eventFanOutThreshold` |
| `SMELL005` | Read-model property fed by more distinct events than `propertyFanInThreshold` |
| `SMELL006` | Event property that no projection, reducer, reaction, condition or specification reads |

### Chronicle store evidence

All read-only; the full command catalog is in `cratis-chronicle-cli-operations`.

| Command | Use when |
| --- | --- |
| `cratis chronicle events get --event-source-id <id> --event-type <types> --output json` | Read one stream's history to check payloads and consecutive repeats; bound it with `--from` and `--to` |
| `cratis chronicle events tail` | Highest used sequence number, overall or with `--event-type` or `--event-source-id`; not a count |
| `cratis chronicle event-types list` and `show` | Stored event type ids and generations |
| `cratis chronicle observers list` and `show` | Compare stored observer ids and positions with the ids the code declares |
| `cratis chronicle failed-partitions list` and `show` | Partitions whose recovery will re-deliver events |
| `cratis chronicle read-models get <read-model> <key>` and `snapshots` | One view instance's current state or captured snapshots, to compare with the fold of its stream |
| `cratis chronicle projections show <identifier>` | Which events and mappings feed a view |
| `cratis chronicle streams closed list` | Which scopes are closed to further appends |
| `cratis chronicle check-release --release <file>` | Check, without registering anything, whether a release is compatible with the store: kernel version, wire contracts and event type registrations |

The C# and Elixir clients can also compare declared artifacts with the store before registration and report likely identity drift, such as a renamed event type or reactor (C#) or a changed schema without a new generation (Elixir). A policy warns (the default), fails registration (use it to gate CI or staging) or skips the check. It is a heuristic: findings are prompts, and it can miss renames.

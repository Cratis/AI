---
name: cratis-screenplay-streams-and-consistency
description: Use when deciding Screenplay stream identities, invariant boundaries, races, retry scope or persisted-event evolution. Not for projection syntax or choosing automation and capture behavior.
license: MIT
---

# Streams and consistency

Decide what each stream *is*, which rules hold atomically and where, and how events may change
later; then express that in `.play` truthfully. The model must say which invariants it protects,
which it only records, and what a retry, a race or a replay does. Grammar lives in the construct
skills; this skill owns the decisions. The `.play` model is the source of truth: a rule that
lives only in code, or only in a description, is a finding, not a solution.

**First append into a scope is not checked by default.** The optimistic strategy compares the scope's tail sequence number; with no matching event yet there is no tail, so two writers opening the same source can both succeed. A concurrency scope alone does not protect "only one writer may open this": enable `ConcurrencyOptions.CheckFirstAppendIntoAScope` or `ExpectingNoMatchingEvent()`, or use a unique event constraint. Treat the default as unchecked until target evidence shows otherwise. Read [references/consistency-and-concurrency.md](references/consistency-and-concurrency.md) ("First append into a scope") for the options and the evidence to require.

## When / when not

- Use for stream identity, invariants, retries and races, splitting or merging streams, events or
  modules, changing an event’s meaning, and reviewing collection- or log-shaped streams.
- Not for projection syntax, reactions or captures; see Route near misses. For outcome specifications, use [cratis-screenplay-specify-outcome](../cratis-screenplay-specify-outcome/SKILL.md).
- When an accepted model covers the change, change the model first; never weaken authorization, `pii` or rules to compile.

## Interview phase
Read [interview prompts](references/interview-batch.md) when identity, competition,
retry, ownership, growth or stored-event history is unsettled. Ask only missing
questions, one at a time; ownership options are in [references/boundaries.md](references/boundaries.md).
Unattended work takes the conservative option and marks it `ASSUMED` in model
`documentation` and the model’s `STATE.md` in the ignored scratch folder.

## Procedure
1. **Establish identity and membership.** For every `concept XId` used as an `identifier`, write
   one sentence: "one business identity per stream: one stream per <business thing>; it answers
   <question>". Run the event-by-event check in [references/stream-patterns.md](references/stream-patterns.md): inspect every
   producer and destination that can write its history (commands, reactions, captures), say why
   each event belongs, and decide retain, split, view instead, or unresolved, by lifecycle and
   invariant consequences, not names or length. For Chronicle keep event-source identity,
   namespace, process-stream routing and concurrency scope apart
   ([references/chronicle-boundaries.md](references/chronicle-boundaries.md)). Declared `eventsource`/`stream`/`streamId` and
   command/specification routes bind and reference-execute as ESM v8.
   The CLI’s bundled compiler must admit the model before Stage checks route support; keep the routing
   contract when target admission requires gap-fill. A `generated identifier` (ESM v7; Stage renders supported UUID/String strategies and v15 freshness; unsupported types/results still refuse -028/-038)
   is generated fresh on each acceptance. It gives no retry or deduplication guarantee; when
   retries must find the same stream, let the caller supply the identifier before the first attempt.
2. **Account for every invariant.** One row per rule in the table from
   `references/consistency-and-concurrency.md`: rule, authoritative inputs, all paths that can
   affect it, intended atomic decision point, exact construct, status (`enforced` / `recorded` /
   `eventual by choice`). Placement:
   - only the command's own inputs: concept `validate`, command `validate`/`require`;
   - supported uniqueness and exclusion/release rules: a named `constraint` (`unique ... on`,
     `unique event`, `released by`); list every event that sets the claimed value;
   - an eligible state-dependent command rule: use `command reads protected` with
     `reads <View>` and `require`; check renderer admission separately. For a legacy or refused
     rule, write the `reads` and `require` as stated intent (PLAY0268/0271 at binding are
     expected in design mode) and
     mark it **NOT enforced in the model today** in the slice `description` with the named target,
     and record requirement, missing guarantee and race consequence in the slice `documentation`. Add a `STATE.md` row
     with an owner. A general "some rules are unsupported" note is not enough.
   - Forbidden: a caller-supplied copy of state in `require`, a boolean attestation input
     (`confirmsX == true`) standing in for a rule, and rules hidden in `handler` or
     implementation-hint prose. An unguarded materialized read is unsafe for a protected
     decision; that is not "read models never drive decisions". See
     the `cratis-chronicle-protect-decision` skill (in `cratis/chronicle`).
3. **Play the races and retries.** For each enforced or recorded rule write the concurrent case
   (two commands at once), the retry case (same request again after a lost reply) and the
   duplicate case (same intent, new id). State the outcome and which construct produces it.
   Check the **retry identity**: the identifier is chosen before the first attempt and reused on
   retry, or the retry creates a second stream.
4. **Set granularity.** One decision usually records one event; several facts are fine when each
   is a fact the business recognises. Different meanings get different events, not a flag with
   nullable siblings. Event properties are required by default (CHR0012, PLAY0350): an optional
   detail is a separate event, and any deviation is justified in the event's `documentation`. One data
   subject per event; never personal data, a secret, or a `pii`/`secret` concept as
   identifier or subject (CHR0034, CHR0052, PLAY0515/0592). Use a surrogate identity
   and protected payload. A stream identity and an event's data subject may differ:
   where admitted, trailing event-property `subject` records that lineage but is report-only
   (PLAY0270), not runtime propagation or generated C# `[Subject]`. Without a
   supplied subject, the runtime defaults to the event source. For stored personal data, use the `cratis-chronicle-protect-personal-data` skill (in `cratis/chronicle`).
5. **Plan evolution.** Read [event evolution](references/evolution.md) before editing stored
   contracts, for change classification, compatibility scenarios and enum-number safety.
   After release-baseline admission, revisions need `newGeneration`. The owning session handles identity-affecting edits using [cratis-screenplay-edit-workspace](../cratis-screenplay-edit-workspace/SKILL.md).
6. **Test ownership and interfaces** with `references/boundaries.md`: ownership interview,
   interface and processor inventory, one real interaction walked across each boundary, coupling
   check. Keep team, module, stream and deployment boundaries distinct; inbound facts via
   Translate; unresolved decisions stay visible.
   Read [references/multi-service-models.md](references/multi-service-models.md) when the system spans several services, each with its own event store and model folder.
7. **Record and gate.** Durable rationale in feature and slice `documentation`; open consistency
   decisions and capability gaps in `STATE.md`. Then the gate below.

## Rules

- Check compiler binding and renderer admission separately. For protected reads, retain the absence and conflict specs and verify that the chosen target preserves protection. See [consistency and concurrency](references/consistency-and-concurrency.md) for admitted shapes and refusals.
- `pii` and `secret` concept markers bind and require at least ESM v13. The compiler rejects compliance on identifiers or enums, and rejects an explicit `subject` on events carrying PII or a subject-scoped secret (PLAY0268). Never remove compliance to pass a tool.
- For stream identities, check [stream ID rules](references/stream-id-rules.md). For generation or stored-name changes, check [event evolution](references/evolution.md) before applying an identity-aware edit. Do not remove stored payload in place.
- Verify contention against the application's store provider. A declared constraint and a passing sequential specification do not establish that competing writes are resolved by the runtime.

**Modeling defaults** (deviate with a recorded reason)
- One business identity per stream; cross-stream references are payload properties.
- A read model's key is not a stream identity. Read [references/read-model-keys.md](references/read-model-keys.md)
  when choosing one id, flat composite key parts (v27) or a composite-typed key.
- Copy the source id into the payload only when a consumer needs it as a value.
- Give each invariant an authoritative atomic decision point and inspect every path that could
  violate it. A constraint violation rejects that command's whole append set; a reaction cascade
  is not one transaction. For rollback and reaction batching (not redelivery deduplication), use [cratis-screenplay-model-automation](../cratis-screenplay-model-automation/SKILL.md).
- Match duplicate protection to scope. A property constraint lets a source re-claim its own
  value; use `unique event` for a fact that is genuinely once-only in its lifecycle, without
  blocking legitimate repeated operations just to make retries safe.
- No calculated events: a value recomputed as source data changes is a read model; a figure
  the business recorded at a point in time (a quoted price) is a fact. Keep an unanswered
  choice as an open question in `STATE.md`; write a decided rejection as `then error`
  (`references/stream-patterns.md`, Core rules that bear on stream design).
- Prefer short business lifecycles (a new stream per period, case or attempt) over an eternal
  stream, when the business has natural ends.
- Compatible change is a new generation; changed meaning is a new event. Corrections are new
  facts, never an edit of history. Redaction and crypto-erasure are compliance operations.
- Team and system often align, but not by law: decide modules on ownership, language and change
  cadence, and record where they differ.

**Review questions** (findings only with a domain consequence): read [references/review-questions.md](references/review-questions.md) for the stream, race, optional-property, boundary and eventual-consistency questions (decision tree and red flags for collection- or log-shaped streams are in `references/stream-patterns.md`).

Availability is not a consistency boundary. Events, projections and reactions run whether or not a slice is available (a reaction is never gated), so a gate never needs a replay; `provide` values are read per request and are no part of a command's decision reads. See `cratis-screenplay-availability`.

## Gate
Do not report done until all hold; otherwise report what is open:
- Every identifier has its identity sentence, the event-membership table and a justified decision.
- Every rule has an invariant-table row with an exact construct or limitation reference.
- Every `recorded` rule has its NOT-enforced marker in the slice `description`, and its requirement,
  missing guarantee, race consequence and intended enforcement owner in the slice `documentation` and `STATE.md`.
- Every changed event has compatibility scenarios; identity changes were made by the identity owner.
- Every changed boundary has a named owner (or `ASSUMED`), callers, processors and contracts.
- Report the compiler result (warnings as errors), executable diagnostics, binding, reference specifications, and delivery (admission, publication, build and tests) separately, naming the tool/version or why a check did not run.

## Verify
- Compile with the CLI-bundled compiler, with warnings treated as errors. Read any refusal
  before editing. Report the tool and version and say what was not run. Parsing and binding
  do not execute specifications; sequential specifications do not prove race safety.
- Value uniqueness: a competing-claim spec (another source, `when <Command>`, earlier fact as
  `given`); once-only facts: the same source repeating; release and reclaim when declared. Pin the
  fixed message with `then error`. Report target-side concurrency evidence separately.
- Retry answers cover a lost acknowledgement, reuse of the operation identity, conflicting
  payloads and duplicate intent under a new identity, where applicable.
- Use the [streams example](references/streams-example.md) for stream membership, constraints or a recorded rule, and the [evolution example](references/evolution-example.md) for generations, renames or changed event meaning. Validate the streams example in source mode and the evolution example in executable mode.

## Route near misses
Read [references/neighbouring-skills.md](references/neighbouring-skills.md) when the work is grammar, Chronicle C# compliance, reactions, slice design, review or rendering rather than stream and consistency decisions.

---
name: cratis-screenplay-declare-slice
description: Use when encoding an agreed command, event, constraint, read model, projection, reducer, graph or query in a Screenplay .play model, or when you need the catalog of every construct a state-change or state-view slice can declare. Not for discovering the business story (use cratis-modeling-discover-timeline), system-initiated work (cratis-screenplay-model-automation), boundary crossings (cratis-screenplay-model-translation), screens (cratis-screenplay-model-interaction) or writing application code against an SDK.
compatibility: Requires the Screenplay CLI.
---

# Declare a slice in the model

## Contents

- What a slice is
- Default path
- How it behaves at runtime
- Check it
- Capability catalog
- Rules that prevent the common mistakes
- Related skills

## What a slice is

A Screenplay model is a set of `.play` files stating who may ask for what, which facts are recorded and which views derive from them. A **slice** is one unit of that behavior, addressed `Module.Feature[.SubFeature].Slice.Declaration`, never by file path. This skill covers the two slice types that carry state:

- `StateChange`: a command decides which events to record.
- `StateView`: a read model is derived from events and answered by queries.

Use once the outcome is agreed and the workspace is set up (`cratis-screenplay-onboard-workspace`). For opaque bodies, use the execution target’s skill (for Stage, `cratis-stage-render-slice`); the DSL itself is not an application SDK.

## Default path

Declare identities and meaningful values as concepts at the application root, then one `StateChange` slice per decision and one `StateView` slice per question. Names are illustrative; use the application's own domain language.

```play
domain Example.Parking

concept PermitId : Uuid
concept PlateNumber : String
  validate
    not empty message "A plate is required"
    max 12
concept ZoneCode : String

module Parking
  feature Permits
    slice StateChange IssuePermit
      command IssuePermit
        id PermitId generated identifier
        plate PlateNumber
        zone ZoneCode
        produces PermitIssued
          for id
          plate = plate
          zone = zone
        returns id

      event PermitIssued
        description "A permit became valid for one vehicle in one zone."
        plate PlateNumber
        zone ZoneCode

      constraint OneActivePermitPerPlate
        unique plate on PermitIssued
        released by PermitRevoked
        message "This vehicle already has an active permit"

    slice StateChange RevokePermit
      command RevokePermit
        id PermitId identifier
        produces PermitRevoked
          for id

      event PermitRevoked

    slice StateView ActivePermits
      readmodel Permit
        id PermitId key
        plate PlateNumber
        zone ZoneCode

      projection PermitProjection => Permit
        from PermitIssued
          id = $eventSourceId
        remove with PermitRevoked

      query ActivePermits => observable Permit[]
      query PermitById => Permit optional
        by id PermitId
```

- `identifier` names the event source; `for id` appends there. `generated` lets the system create it; `returns id` hands it back.
- `produces` maps every required event property; nothing is copied by name. A projection does copy same-named properties, so only `id` needs a line.
- The store enforces one active permit per plate across event sources; revoking releases the claim. A read-then-decide check would race.
- The list query is `observable` because read models are eventually consistent.

## How it behaves at runtime

- **Order:** authorization, property rules, required reads, provided values, `require`, then productions and response. The first refusal wins.
- **Rejections:** every failed rule rejects, whatever its `severity`; severity only guides presentation. A protected read that finds no instance rejects.
- **Appending:** an accepted command's events commit together. A constraint violation at append rejects the command and commits nothing. Under `command reads protected`, a relevant fact appended between deciding and committing is a conflict; a constraint rejection takes precedence.
- **Views:** projections, reducers and graph projections follow the append. They are eventually consistent and rebuild from replay.
- **Verdicts:** source validation, executable binding, reference execution and target admission are separate. A bound model may contain opaque behavior that the reference runner cannot execute.

## Check it

Run `screenplay <folder>` from the model root; expect `0 error(s)`. Warning `PLAY0533` (nothing issues the command yet) is cleared by adding the interaction, never by suppressing it. With read models, also run `screenplay <folder> --check field-origins` and read `PLAY0534` (no `--warnaserror` while `PLAY0533` remains): a read model nothing builds or a top-level field nothing fills, which plain compilation never reports; the check is skipped while source errors remain. Map the field from an event that carries the value; `optional` does not clear it. Then specify the outcome (`cratis-screenplay-specify-outcome`) and run `screenplay test <folder>`; `cratis-screenplay-accept-model` gives the executable and target verdicts.

## Capability catalog

### Application root and structure

Read [structure and imports](references/structure-and-imports.md) when composing files, placing declarations or writing text and code bodies.

- `domain <Qualified.Name>`: names the application; root document, first.
- `numbers exact`: exact decimal literals; first line of its file. Authoring-only.
- `command reads protected`: opts commands into protected `reads`; omitted `by` uses the command identifier. Whenever a command decides from state.
- `reaction batches atomic`: a reaction's events for one trigger commit together (automation).
- `time zone "<IANA id>"` / `time zone configurable default "<IANA id>"`: zone for `today`/`now`; the second lets the host override it.
- `import "<pattern>"`: loads `.play` files relative to the importer (`*`, `**`, `?`, `..`); inside a `module`/`feature` it places their top level there.
- `import <Qualified.Name> [from "<origin>"]`: names another application's contract; loads no file.
- `module <Name>` / `feature <Name>` (features nest): address segments; take `description`, `documentation`, `purpose`, `provide`, `available`, `authorize`, `depends on`.
- `slice <StateChange|StateView|Automation|Translate> <Name>`: one unit of behavior.
- `depends on <Module[.Feature]>`: dependency metadata. `shows event|readmodel <Path>`: draws another slice's declaration here; presentation only.
- `seed ["<name>"]` with `for "<event source id>"` groups: starting facts, separate from the executable model. Stage replay-checks each group, warns on refusals and skips sources with existing events.
- `example <Name> : <Command|Event>` with mappings: a named value for specifications and screen design data.
- Root only: `concept`, `type`, `policy`, `audience`, `availability`, `purpose`, `persona`, `sink`, `eventsource`, `system`, `secret`, `trigger`, `statemachine`, `workflow`, `seed`.
- Text: `description "<text>"` or a fenced block (meaning), `documentation` with a `markdown` fence (reasoning behind a tradeoff); text enforces nothing.
- `file <repository-relative path>` or a tagged fence: attach code; `file` on a pure declaration is navigation only. `implementation` with `hint "<text>"` records intent on supported owners.
- `@<name>`: a property name that is also a keyword.

### Concepts, types and generated values

Read [concepts and generated values](references/concepts-and-generated-values.md) for value rules, generation strategies and compliance markers.

- `concept <Name> : <Bool|Date|DateTime|Decimal|Int|String|Uuid>`: a named value; default for every identity and meaningful value.
- `concept <Name> : Enum` with `<member> = <number>` lines: a closed set.
- `validate` on a concept: rules wherever the value appears, query parameters included.
- `validate checksum luhn|mod11|mod97`: a valid check digit.
- `type <Name>` with property lines: a composite shape.
- `<Type>[]` collection, then `optional` for an absent value: `tags String[] optional`.
- `generate <strategy>`: how a `generated` value is made; a `Uuid` concept generates random UUIDs without a line. `uuid` or `uuidv7` (random or time-ordered UUID), `ulid` or `typeid "<prefix>"` (time-ordered text), `nanoid [<size>]` or `bytes <count> base64url|hex|base32` (compact random text), `pattern "<pattern>"` (readable references with digits, letters and UTC date parts), `random <min>..<max>` (an `Int`, never an identifier), `rule <Name>` with one body (host code).
- Modifiers on the `generate` line: `prefix "<text>"`, `case lower|upper`, `alphabet "<chars>"`, `checksum luhn|mod11|mod97`.
- `generate sequence`: reserved and refused; never imitate it in a handler.
- `pii` (or `personal`), `secret`, `pii special <category>`, `pii criminal`, `pii|secret reason "<text>"`, `secret scope subject|namespace|global`: compliance markers on every concept holding personal data or a credential.

### Commands

Read [commands](references/commands.md) when writing properties, reads, validation, productions, responses or handlers.

- `command <Name>`: one decision; share a slice only for the same decision from different callers.
- `<name> <Type> [generated] [identifier]`: input; `identifier` names the event source.
- `reads <ReadModel> [as <alias>] [by <property>]`: state the decision consults as `<alias>.<property>`; needs `command reads protected`. A `by` block of key parts is authoring-only.
- `validate` block: property rules (`<property> <operator>`; on a concept without the property) and `require <condition>` whole-command conditions, each optionally with `message "<text>"` and `severity error|warning|information`.
- Rule operators: `not empty`, `min`, `max`, `length ==`, `decimals <=`, `==`, `!=`, `>`, `>=`, `<`, `<=`, `all >`, `all >=`, `starts with`, `ends with`, `contains`, `not contains`, `matches email|"<regex>"`; `rule <Name>` with a body for what only code can state (a bare one is authoring-only), or a `file` or fenced block under a command's `validate`. Types, clock operands (`today`, `now`, `date of`) and `and`/`or` precedence: Validation and Conditions in [commands](references/commands.md).
- `authorize <policy expression>`: who may call; enclosing module and feature gates also apply.
- `produces <Event>` with `for <property>`, `tag <value>` and `<property> = <source>` lines: records a fact. Default.
- `produces when <condition>` with the production beneath: only when the condition holds; each evaluated independently.
- `produces event <Name>` with `<name> <Type> = <source>`: single-producer inline event. Allows a rename-only `id`; extract for `generation` or `public`.
- `produces operation <Name>`: declared external work (automation).
- `returns <property>` or a `returns` block of `<name> = <source>`: the response.
- `calendar "<IANA id>"` / `calendar from $context.<member>`: the zone for this command's clock operands.
- `concurrency` with `eventSource`, `sourceType`, `streamType`, `streamId`, `events`: the intended append-check scope. Not bound for execution (the store's default optimistic check applies); never with `reads`.
- `handler` with unconditional `produces`: body supplies whole payloads; the model fixes event types, count, order and destinations.
- `handler` with bodyless `implementation`: binds as pending (`PLAY0695`); attach one verified body before target execution.
- `may produce` inside `handler`: declares allowed events and destinations when the body must choose events, count or order. Never combine with `produces`.
- `stream …` (`cratis-screenplay-streams-and-consistency`) and `available …` (`cratis-screenplay-availability`).

### Events and constraints

Read [events and constraints](references/events-and-constraints.md) when naming, evolving or sharing events, or enforcing uniqueness.

- `event <Name>` with property lines: a past-tense fact; may have no properties. The event source id is never payload.
- `subject` after an event property: whom the fact is about. Report-only.
- `tag <value>`: stored on every occurrence.
- `id "<old name>"`: keeps the stored name after renaming a stored event.
- `event <Name> generation <n>`: a new shape of a stored event; keep every earlier generation.
- `public event <Name>`: a contract other applications may consume.
- `event <Name> from "<origin>"`: another application's contract; implies `public`.
- `constraint <Name>` with `unique <property>[, <property>] on <Event>`: one holder across sources. Prefer one required key; Chronicle joins components with `-` before hashing. Renames trigger reindexing.
- `unique event <Event>`: at most one such event per event source.
- `released by <Event>`, `message "<text>"`, `ignore casing`: release, rejection text, case-insensitive values.
- `constraint` with `file <path>`: uniqueness already in code; prefer the declarative forms.

### Read models and projections

Read [projections](references/projections.md) when building a view from events, [read identity](references/read-identity.md) when a decision reads the wrong instance or a lookup is ambiguous, and [projection replay](references/projection-replay.md) when a replay creates, resurrects or loses rows or joined values.

- `readmodel <Name>` with properties; `key` marks identity, several `key`s a composite key.
- `passive`: replayed for command decisions only, never stored or queried.
- `sink <Name>` on a read model or graph: stores it in a named sink.
- `projection <Name> => <ReadModel>`: the default view builder.
- `from <Event>[, <Event>]` with mapping lines: creates or updates the selected instance.
- `key <expr>` on a `from`, or a `key` block of `<part> = <expr>`: select by payload value or composite key. `key literal "<text>"`: one summary instance for every event.
- `every` [`exclude children`]: mappings for every subscribed event.
- `all`: every event type in the sequence. Rare.
- `join <label> on <property>` with `with <Event>` blocks: keeps another entity's values current.
- `children <property> identified by <expr>` with `parent <expr>`, `insert first|last`, `sort by <path> [ascending|descending]`: a collection.
- `nested <property>` with `clear with <Event>`: one optional sub-object.
- `remove with <Event> [key <expr>]`: deletes the instance, or a child in `children`.
- `remove via join on <Event>`: in `children`, removes the child from every parent.
- `variant <ReadModel>` with `enters on <Event>`: an identity lives in exactly one of several read models.
- `no automap` / `automap`: same-name copying off or back on.
- `sequence <Name>`: a named event sequence instead of the default.
- Mappings: `target = <expr>` (or `set target to`), `set once`, `clear`, `increment`, `decrement`, `count`, `add … by`, `subtract … by`. Dictionary entries written or removed through a dynamic-key target are authoring-only.
- Expressions: event paths, `$eventSourceId`, `$eventContext.<member>`, `$causedBy.subject|name|userName`, literals; backtick templates are authoring-only. No infix arithmetic.

### Reducers, graphs and sinks

Read [reducers, graphs and sinks](references/reducers-graphs-sinks.md) when a projection cannot express the view or the question is about paths.

- `reducer <Name> => <ReadModel>` with `on <Event>` rules, each with a body, and an optional `from <Source>[.<Stream>]` filter: code over previous state and event; keyed by event source id.
- `graph <Name>`: relationship view; each `node` type has one required scalar `key`.
- `edge <Name> source <Node> target <Node> [identified by <property>]`: directed link; use the extra identity for parallel edges.
- `projection <Name> => graph <Graph>`: node `from`/`remove with` by `key`; use `every` for shared node mappings. Edge handlers use `source`, `target` and any declared `identified by`.
- `foreach <collection>` on a graph handler: run once per item of a top-level composite list in the event.
- `detach` on node `remove with`: delete incident edges; otherwise they may dangle.
- `query … graph <Graph>`: path `match`, `optional match`, equality `where`, and mapped `return`.
- `collect` in a graph query `return`: child rows via one hop from a single root-node match; no optional match or nested collect.
- `sink <Name> for readmodels|graphs`: declare storage; select it with `sink <Name>` on a view or graph.

### Queries

Read [queries](references/queries.md) when choosing result shapes, parameters or scope.

- `query <Name> => <ReadModel>[]` or `<ReadModel> optional` with `by`: list or keyed lookup. Declarative required singles and unkeyed optional singles do not bind.
- `observable`: live delivery instead of snapshot; use for open views. Reference execution still returns a snapshot.
- `by <name> <Type>`: caller key for optional lookup or list narrowing; a `by` block names composite parts for an optional lookup.
- `filter <name> <Type> [optional]`: for read-model lists only; equality on a same-named property with matching scalar type. `from <source>` is authoring-only.
- `scoped to identity|global`: rows beyond the tenant default. Authoring-only; pair `global` with `authorize`.
- `authorize <policy expression>`: a refusal is a denial, not an empty list.
- `narrow <Policy>`: drops each row of a list the policy denies for the caller; one per query.
- `performer` with one `file` or fenced body: opaque read for logic a projection cannot express. Stage supports snapshots and live collections over built views, not live singles.

### Context, identity and provided values

Read [context and identity](references/context-and-identity.md) when a mapping, condition or gate reads the call, the caller or configuration.

- `$context.command|arguments|tenant|occurred|causedBy|causation|identity` (the call) and `$identity.id|name|userName|isAuthenticated|roles|claims.<name>` (the caller). In `produces` only `$identity.id|name|userName`, `$context.occurred` and `$context.causedBy.*` execute.
- `$env.<NAME>`: deployment configuration; authoring-only in conditions and mappings.
- `identity` block of `<name> <Type> from claim "<claim>"` or `from query <Query> by <expr>`: caller details. Authoring-only.
- `context` block of `<name> time zone`: per-call zones for `calendar from`.
- `provide <name> <Type> [optional] from <literal|expr|host|query <Query> by <expr>>` or with a body: a `$context` value beneath; nearest wins.

### Policies, personas and purposes

Read [policies and purposes](references/policies-and-purposes.md) when gating access or recording why personal data is processed.

- `policy <Name>`: a named access rule; one `require` over `authenticated`, `anonymous`, `role "<role>"`, `claim "<claim>" matches subject|"<value>"|<path>` with `not`, `and`, `or` and parentheses, or one `file` or fenced body (opaque code) instead.
- `reads <ReadModel> [as <alias>] [by <property>]` in a policy decides from recorded state (absence denies); `<input> <Type>` lines declare typed inputs that `authorize <Policy>` maps.
- `authorize <policy expression>` on module, feature, command or query: nested gates only narrow.
- `persona <Name>` with `goal`, `policy`: a kind of person; specifications run as one.
- `purpose <Name>` (`basis`, `interest`, `condition`, `authorization`, `subjects`, `retention`, `recipient`, `transfer … safeguard`, `erasure exception`), cited as `purpose <Name>`: why personal data is used. Report-only.

The rest of the language (reactions, systems, workflows, captures, screens, specifications, availability, authentication, extensions) is mapped to its owning skill in the [language map](references/language-map.md).

## Rules that prevent the common mistakes

- Events are past-tense facts with one purpose each.
- Mappings copy values; accumulate with `add`/`subtract` in the projection or compute in a `handler`.
- Rules and policies cannot refer to a `generated` property; it does not exist yet.
- A key on one `from` does not carry over to another; remove with the same key rule that created the row.
- One projection or reducer per read model (`PLAY0191`).

## Related skills

- `cratis-modeling-discover-timeline` before encoding an unresolved ownership decision.
- `cratis-screenplay-specify-outcome` to prove destination, payload and view.
- `cratis-screenplay-edit-workspace` to change a model through reviewed proposals.
- `cratis-screenplay-handoff-slice` when the slice is ready for implementation.

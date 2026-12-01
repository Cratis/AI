---
name: cratis-chronicle-record-event
description: Use when declaring a Chronicle event type, recording facts directly, checking append outcomes, reading a sequence, seeding history, or correcting, compensating, redacting, copying or importing stored events. Not for returning events from an Arc command or designing concurrency guards.
---

# Record a fact in its intended history

An event says what happened. Its **type ID and generation** identify the registered schema; its **source ID** identifies the instance it happened to. Its **sequence number** is its position across all sources in one sequence, store and namespace, not the instance's revision. The kernel records the serialized content together with its context. Observers process accepted events independently of the writer.

If an Arc command returns events, let Arc append them; do not append them again (`cratis-arc-declare-command`). For publishing a contract to another store, use `cratis-chronicle-publish-contract`; writing to the event log does not publish to the outbox.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

Python has no usable Chronicle client: a Python program sends the intent through the HTTP API of the service that owns the history, and that service records the fact.

## Default path

1. Declare one immutable, past-tense fact with just the data it carries; model an optional fact as its own event type rather than an optional member. Register its type in the writer's store. Start at the first generation; keep the type ID stable across renames.
2. Select the intended namespace and its event log. Append the fact with the stable, non-personal source ID of the affected instance, not a newly generated ID for each write.
3. Inspect the outcome. On acceptance, retain the assigned position. On refusal, distinguish schema or constraint violations, concurrency conflicts and other errors; do not report success. The kernel validates content against the type's registered schema and reports a mismatch as a schema constraint violation naming the failing path, not as an error; nothing is appended. If the decision depended on state that changed, decide again rather than resubmitting the stale fact.
4. A lost response is **not a refusal**. Reconcile the original attempt in the same history or retry with its original idempotency key if it was a keyed append. Correlation alone does not deduplicate. Observer timeout does not undo storage.

## Capability catalog

Not every SDK exposes every entry; your language reference states what is not supported and what to do instead. Entries marked C# only exist in no other SDK.

**Declaration and routing**

- **Event identity:** register a schema under its type ID; pin the ID explicitly for shared contracts, collisions or renames.
- **Payload shapes:** each SDK defines which field types an event may hold and how identifiers, dates, enums, geospatial and polymorphic values are stored. Use the SDK's typed values rather than strings or hand-written equivalents; an unsupported shape fails at registration, not at append. Treat an existing enum's member order and values as part of the contract: add new members at the end.
- **Generation:** retain compatible changes within a generation; pair incompatible shapes with migrations (`cratis-chronicle-evolve-event`).
- **Source ID:** use a typed identifier where available to keep instance keys distinct from stream IDs, subjects and type names.
- **Declared source:** register a named source definition with optional description and concurrency dimensions; inspect definitions when resolving a route dynamically.
- **Declared streams:** name streams within the source; use the declared-source append to validate the stream name and derive the route. The stream instance ID still comes from the caller.
- **Free-form route:** supply source type, stream type and stream ID directly only when the writer already owns the routing convention.
- **Tombstone:** mark terminal meaning where the consumer recognizes it; this is neither a write prohibition nor personal-data erasure.
- **Compensation declaration:** identify the original event type a corrective type can compensate before writing a linked compensation.
- **Subject:** derive the person the fact concerns from its content or supply the subject when appending; not the actor (`cratis-chronicle-protect-personal-data`).
- **Serialization-time enrichment:** use a registered payload-information provider for shared content that belongs in the serialized event rather than its envelope.

**Append and coordinate**

- **Single append:** record one registered event at the next available position; the event log is the normal sequence.
- **Single-source batch:** append several facts from one decision in order, atomically; inspect the batch outcome and assigned positions.
- **Mixed-source batch:** provide an ordered entry per event with its own source and routing metadata when one decision affects several histories in the same sequence.
- **Operation builder:** accumulate writes grouped by source, inspect or clear the pending entries, then perform the batch when its membership is known.
- **Occurred time:** override recording-time defaults for a fact known to have happened earlier; timestamp does not determine position.
- **Correlation, causation and identity:** every stored event records which operation it belongs to (correlation ID), why it happened (causation chain) and who caused it (identity, with an on-behalf-of chain for delegation). Set them once where a request or background job enters; the client attaches them to every append in that context, and work that leaves that context (a new thread, process or independent task, depending on the runtime) must carry them explicitly. With no identity supplied the client records its predefined default, not a person. They are metadata, not authorization: keep them separate from business payload, retry keys and the personal-data subject. When the kernel authenticates the caller as a signed-in user, that user is recorded and a supplied identity is ignored. The API is in this skill's language reference or in the language reference of `cratis-chronicle-connect-application`.
- **Static or supplied tags:** classify a type once or label a particular event or batch at append time for plain-tag selection.
- **Named tags:** attach a name with a value (for example a runtime identifier); never put secrets or erasable personal data in tags. Names and values match exactly and case-sensitively.
- **Query by named tag (server operation only):** no SDK has a typed query for it. The server's event-sequence gRPC service pages matching events (`QueryEventsWithNamedTags`) or counts them over time (`SequenceHistogramWithNamedTags`). Each criterion is a name only (any value), a name and one value, or a name and a set of values (any of them). An event matches if it meets any criterion; an event without the name, or with another value, does not. The criteria then combine with the other filters (source, types, plain tags, dates). An empty criterion list or an empty value set is rejected, never widened to all events.
- **Tag enrichment (C# only):** use ambient scopes or registered enrichers for additive cross-cutting named tags, not payload mutation. Applied on every append path (including batches and units of work, resolved when staged) and merged without duplicates; enrichers are pure, synchronous and additive.
- **Audience (C# only):** derive the audience tag from a member or require an audience on an addressed type; an audience filter is not authorization.
- **Concurrency guards:** supply the expected history scope (per source for a batch) when an append depends on an earlier read; do not assume plain append protects that read (`cratis-chronicle-protect-decision`).
- **Keyed append (C# only):** supply a stable operation key for one event or an ordered batch; retain the same key, content and order on retry. Distinguish already accepted from an idempotency conflict, including unverifiable content.
- **Prepare:** capture serialization once for subsequent append; use a prepared batch when the exact enrolled entries must be preserved.
- **Verify stored content:** compare a prepared payload at the suspected position; unavailable evidence after revision or erasure is neither equality nor proof of absence.
- **Unit of work:** stage through the transactional sequence, then have one owner commit and check the final outcome or roll back before completion. Staging is not persistence; an immediate append is not rolled back with the unit.
- **Request completion:** when the response promises persistence, complete the owned unit before starting the response, not after the handler returns.
- **Append notifications:** subscribe to client append operations/results for local instrumentation; use a reactor instead for durable processing.
- **Wait for completion:** wait for observer progress only when the next action depends on it; check the completion outcome independently of acceptance.

**Correct, close or transfer history**

- **Correct a recorded fact:** if something new happened in the business (a later decision, change or reversal), append a new fact or a declared compensation. If nothing new happened and the content was recorded wrongly (a bug or data-entry error), revise that position instead where the SDK supports revision (otherwise append a correcting fact). The replacement must have the same event type ID; the original content and revision history are kept, and affected replayable observers replay. The kernel applies a revision asynchronously, so a successful call means accepted, not applied: confirm by reading the event's revisions. Revision is not idempotent: after an unknown outcome read the revisions first, never repeat the call blindly.
- **Compensate a position:** append a declared compensation linked to the original; the kernel refuses a type not declared for the original's type and gives the compensation the original's source, stream and subject. Observers implement the business effect; the original is unchanged.
- **Complete a stream:** close the selected stream or closure scope to later ordinary writes; use an expected tail when closure must be conditional. Use `cratis-chronicle-constrain-append` for event-triggered closure/reopening.
- **Inspect or reopen closure:** query one scope or list closed scopes (each shows whether an operator or a closing event closed it) before administrative action. Where explicit reopening is available it takes a reason and reopens only a manual completion with exactly the same dimensions; a closure owned by a closing event reopens only through its configured reopening event.
- **Redact:** replace the content of one position, or of a source's events in this sequence (optionally narrowed by type), with a redaction marker holding the reason and the original type; keep personal data out of the reason. Position, routing identifiers, tags and subject remain; the marker keeps the original Occurred, CorrelationId and CausedBy (not causation property values) and the event's own context records the redaction. So redaction is neither deletion nor anonymisation, and it selects by source, not every event that mentions a person. The kernel applies it asynchronously: a successful call means accepted. It does not reach earlier copies (outbox/inbox forwards, exports, backups) or erase derived read models by itself: replayable observers of the affected types replay, and an observer that also handles the marker (where the SDK supports it) cleans up what it derived; verify each before reporting an erasure complete. Not a reversible correction.
- **Copy:** submit a job to copy a source's history to a different source, optionally filtering types; job submission is not completion.
- **Import:** stream ordered historical entries with original occurrence and provenance; select rejection or skipping of invalid input and inspect counts, ranges and indexed failures. Import assigns new positions; it is not one atomic append.
- **Import session:** begin or reattach by import ID, add chunks, observe acknowledgments/progress, complete or abandon. Resume from the acknowledged prefix, not the start; abandonment need not undo durable entries.
- **Import controls:** tune events per chunk, concurrent chunks and retry budget for load; distinguish waiting for commit from submission and use stable entry keys for repeat imports.

**Inspect and bootstrap**

- **Read by source:** retrieve the instance's events narrowed to relevant event types and route when reconstructing or verifying history.
- **Read from position:** scan from a sequence number with optional source/type filters; the erased-properties read for that representation is C# only.
- **Read metadata:** fetch context by one position or several without reading payloads; useful for reconciliation after an uncertain response.
- **Existence:** ask whether the source has events rather than materializing its history.
- **Sequence bounds:** read the next number for sequence state or the tail, optionally narrowed to a history; neither reserves a position.
- **Observer-specific tail:** find the tail relevant to an observer rather than comparing it to unrelated events.
- **Page or read latest (C# only):** bound a browse request, choose direction and filter by source, stream, types or tags before limiting results.
- **Seeder:** declare repeatable startup facts by source, using homogeneous events, mixed events or routed entries. Register globally or for a particular namespace; use explicit registration when the application controls bootstrap. Unscoped (global) seeds reach every existing namespace and every namespace created later, in every environment; scope sample or demo data to a namespace and gate it by configuration, because seeding has no notion of development versus production.
- **Seed reconciliation:** an occurrence already seeded with the same source, type, route, content and tags is not appended again, so keep those and the intended multiplicity stable; a changed entry is appended as a new fact. Removing a seed declaration does not remove history. Seeding is not a user action or a history migration.

## Verify the write

In a disposable namespace, append once and check acceptance. Read the same sequence for that source and type; match the assigned position, route and content. If no match appears, check store, namespace, sequence, source ID, type registration and any read filter before attempting another write.

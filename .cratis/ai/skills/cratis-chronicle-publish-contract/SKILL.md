---
name: cratis-chronicle-publish-contract
description: Use when publishing a public contract from one Chronicle event store to another and verifying receipt. Not for reacting to a fact within its owning service (use cratis-chronicle-react-to-fact).
compatibility: A supported application client and access to the intended kernel.
---

# Publish a contract between event stores

Visibility answers **what may leave** the producer; the outbox answers **what was published**. A subscription belongs to the destination store. It selects events from the source outbox and the kernel appends them to `inbox-{sourceEventStore}` in the matching destination namespace. The consumer observes those stored copies. Visibility alone does not publish, and registration does not prove delivery or handling.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

## Default path

1. Use two disposable stores with a common namespace. Names here are illustrative: `dispatch` owns private inspection details; `tracking` needs only `ParcelCleared`. Agree on the public type ID, generation, parcel key and approved fields. Register the public contract with a producer that can declare its visibility. Register the same type ID and generation in `tracking` too: with persistent kernel storage, forwarding cannot append a type the destination has not registered. Verify both registrations before writing.
2. Keep the inspection in the event log. Publish only the cleared fact to the outbox and check the append result. Do not put private values in tags, keys or other forwarded metadata. If recording and publishing are separate appends, plan for a crash between them; they are not atomic.
3. In the destination select only the contract the consumer handles. Let shared origin and observer declarations provision the route when your SDK infers routes; otherwise register one stable, explicitly filtered subscription. Do not install both for the same feed. Observe `inbox-dispatch`, not the destination event log.
4. With a bounded wait, verify the expected parcel key and payload in that inbox and the absence of the private inspection. Verify the handler's effect independently. If delivery is missing, check the source outbox, matching namespace, stored definition, the type's registration in the destination and forwarding progress in that order. An inbox row with no effect points to consumer processing instead.

## Capability catalog

C#-only: derived publication, the output sequence override, keyed append-once, named tag and audience selection, and pinned generation delivery. From any other SDK, let a C# client own that producer or route definition and do not overwrite it.

- **Public or private registration:** Declare public eligibility for a deliberate external contract; keep internal types private. A contract origin can imply public visibility where supported. Unspecified visibility permits appends with a warning; it is not evidence of a public contract.
- **Sequence checks:** The outbox refuses private types; the event log refuses public ones. Other sequences do not enforce this boundary. A visibility failure rejects the whole append batch. Outbox browsing shows only currently public types, so a filtered view is not a security audit of raw contents.
- **Direct publication:** Append to the source outbox for one public fact per business occurrence, even when consecutive payloads match. With keyed append-once, retain a distinct publication key per occurrence and reuse it only for an identical retry; reconcile conflicts.
- **Derived publication:** Choose an event-target projection or reducer when only changes to accumulated state should publish. Its last publication for the key is its fold state; unchanged steps publish nothing, retrying a step does not duplicate it, and replay can append new history. Removal cannot retract a publication. Compliance-marked target schemas are refused.
- **Output sequence override:** Select a named sequence on the event target only for output other than cross-store publication. The sink defaults to the outbox and cannot target the event log. An observer's input sequence does not select its output.
- **Implicit forwarding:** Declare the external origin of shared types when observer discovery should own the filter. A contract assembly can supply a common origin; a type can override it. Participating observers contribute their consumed types to the source's combined filter. Keep inferred inputs from one source.
- **Observer source override:** When shared contracts lack origin, declare the external store on a supported observer instead. Do not also declare an explicit input sequence on that observer. A local origin alone does not select the local outbox.
- **Explicit subscription:** Supply a stable destination-scoped ID, source store and type selection when the feed needs independent lifecycle or no implicit route exists. Identical registration is safe at startup; a changed definition under the same ID updates the route.
- **Type selection:** Add the needed registered contracts or supported type IDs. An unconfigured builder can expand to the client's known types at registration, not a promise to follow every future source type.
- **Declarative registration:** Use a discoverable subscription definition where supported to keep the ID, source and type selection together; register it at startup instead of issuing a second imperative subscription.
- **Named tag selection:** Narrow the selected types to tagged publications: values for one name are alternatives; different names must all match. Untagged events fail the filter. Updating a filter neither removes inbox history nor backfills previously skipped rows.
- **Audience selection:** Use the audience shortcut for the named `audience` tag when one outbox serves several recipients.
- **Compatible generation delivery:** Forward the source generation if registered by the target, else migrate down to its highest compatible generation. A type the target has not registered skips generation selection, but with persistent storage its inbox append still needs the schema: it fails, and the forwarding partition retries, until the target registers the type. A registered type with no compatible generation or migration parks the partition.
- **Pinned generation delivery:** Choose a generation per selected type when the inbox schema must stay fixed across live delivery, catch-up and replay. Register it at both ends; ambiguous or conflicting pins fail registration. Fix missing schema or migration before recovery.
- **Inspect or remove:** List destination definitions to check identity, source and filters. Unsubscribe by ID to stop forwarding, not to erase the inbox or reset progress.
- **Namespace and history:** Matching namespace names are case-insensitive; forwarding does not create a missing source namespace. A fresh subscription reads retained history from the beginning; an existing checkpoint resumes even after a disconnect.
- **Metadata and protection:** Forwarding preserves event-source identity, stream route, tags and subject. A missing target subject key may be copied if permitted; an erased subject's blocked key is not restored. Handle downstream copies separately from namespace-wide key erasure.
- **Recovery:** Replay the inbox observer to reprocess existing rows. Replay the source forwarding observer only to deliver retained publications again: this can append additional inbox rows. Make downstream effects tolerate repeats.

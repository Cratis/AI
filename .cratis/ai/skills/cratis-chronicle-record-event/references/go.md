# Record an event with Go

Use `github.com/cratis/chronicle.go` (import as `chronicle`) and its named subpackages. Connect to a running kernel. Names are illustrative. Keep the source ID outside the payload.

## Record and confirm

```go
type DockAssigned struct {
    Dock string `json:"dock"`
}

registry := chronicle.NewRegistry()
assigned, err := chronicle.RegisterEvent[DockAssigned](registry)
if err != nil { return err }
// Local development only; use deployment credentials and TLS settings in production.
client, err := chronicle.Dial(ctx, chronicle.WithConnectionString(endpoint), chronicle.WithDevelopmentDefaults(), chronicle.WithRegistry(registry))
if err != nil { return err }
defer client.Close()
store, err := client.EventStore(ctx, "dispatch", chronicle.WithNamespace("north"))
if err != nil { return err }
seq := store.EventLog()
source := events.SourceID("delivery-37")
fact := DockAssigned{Dock: "A2"}
r, err := seq.Append(ctx, source, fact)
if err != nil { return err }
if err := r.Err(); err != nil { return err }
position := *r.Position
rows, err := seq.ReadSource(ctx, source, eventsequences.SourceFilter{EventTypes: []events.TypeRef{assigned.Ref()}})
if err != nil { return err }
// Match row.Context.SequenceNumber to position and check row.Content and row.Context.
```

Positions start at zero across the sequence. For another sequence use `seq, err := store.EventSequence(id)`. On error inspect the result **as well as** the error: `Committed` is durable even if a requested check was unsupported; `Rejected` with violations stored nothing. Use `errors.As` on `r.Err()` for `*eventsequences.ConstraintError` and `*eventsequences.ConcurrencyError` and retain `Errors` and both violation lists. A transport failure or `*eventsequences.OutcomeUnknownError` after dispatch is not a confirmed rejection: reconcile in the original history; do not blindly retry.

A consumer that must acknowledge, redeliver or dead-letter its input classifies each append in this order:

| Evidence | Outcome | Do |
| --- | --- | --- |
| `errors.As(err, &unknown)` on the returned error, with `unknown` a `*eventsequences.OutcomeUnknownError` | Sent; may be stored. Includes a call cancelled or timed out after dispatch | Reconcile by reading the history; never redeliver blindly |
| `r.Disposition == eventsequences.Committed` | Stored, whatever `err` says | Acknowledge |
| `r.Disposition == eventsequences.Rejected` | Refused; nothing stored | Dead-letter or report. Retry the unchanged append after a delay only when both violation lists are empty, `r.Errors` is non-empty and every entry is `eventsequences.ConstraintIndexUnavailable`. `errors.Is` alone is not enough: it also matches a result that carries a violation or another error |
| Any other non-nil error, such as `chronicle.ErrClosed`, `chronicle.ErrInvalidConfiguration`, `chronicle.ErrNotRegistered` or a context error | Refused locally before dispatch; nothing was sent | Redeliver freely for `ErrClosed` and a context error; fix the code for the other two |

Test the returned error for the first row, not `r.Disposition == eventsequences.Unknown` or `r.Err()`: the empty result of a local refusal also reads as unknown. Give each append a context that outlives the shutdown signal, bounded by its own deadline. An append context derived from the signal context is cancelled mid-call on shutdown and turns work that would have committed into unknown outcomes. Never treat every error alike: redelivering an unknown outcome can duplicate the event, and reconciling a write that was never sent wastes the recovery path.

## Declare and route

- Registration defaults to the Go type name and generation 1. Pass `events.WithID("dock-assigned")` only to keep a stored ID stable across a type rename, to resolve a name collision, or to match an ID another system publishes. Pass `events.WithGeneration(2)` with a migration for incompatible changes (`cratis-chronicle-evolve-event`). Use `events.WithTags("dispatch")` for type-level classification; `events.WithTombstone()` for a terminal fact, not erasure or a closure guard. Register the compensating type with `events.WithCompensationFor(assigned)`.
- `store.EventSources().Register(ctx, eventsources.Definition{Name: "Delivery", Concurrency: eventsources.EventSourceID, Streams: []eventsources.Stream{{Name: "Transit"}}})` returns an error. Both definition and stream accept `Description` and a `Concurrency` bitmask (source ID/type, stream type/ID). These flags don't select the client's append scope.
- Pass `eventsequences.WithEventSource("Delivery")` and `eventsequences.WithRoute(eventsequences.Route{StreamType: "Transit", StreamID: "leg-3"})` to `Append` or `AppendMany`. Named source must agree with any non-default route source type, and non-`All` stream type must be declared. For free-form routes set `Route.SourceType` directly. Defaults are `Default` / `All` / `Default`; stream ID is not inferred.
- `eventsequences.WithSubject(subject)` overrides a type-level `events.WithSubjectResolver(func(e DockAssigned) (events.Subject, bool) { ... })` or a scalar field tagged `chronicle:"subject"`. A resolver returning false goes straight to the source ID, bypassing the field. Without resolver or explicit subject the tagged field wins if present, otherwise the source ID.
- `eventsequences.WithOccurred(occurred)` overrides kernel append time without changing order. `WithTags("urgent")` and `WithNamedTags(events.NamedTag{Name: "zone", Value: "west"})` add envelope labels. Exact named pairs coalesce; name cannot be blank.
- Set audit context with `metadata.WithIdentity(ctx, actor)`, `metadata.WithCausation(ctx, cause)` or `metadata.WithCausationChain(ctx, chain)`, and `metadata.WithCorrelation(ctx, id)`; pass each returned context onward. `eventsequences.WithCorrelation(id)` explicitly selects the operation UUID. Client options `chronicle.WithIdentityProvider`, `WithCorrelationProvider`, `WithCausationProvider` and `WithRootCausation` supply per-call policy; without providers, context supplies audit values, missing identity becomes NotSet, missing correlation gets a UUID, and there is no implicit root.
- To record the causing HTTP request, wrap each registered `net/http` handler once, not the mux, and append with `r.Context()`: `mux.Handle("POST /docks/{dock}", httpcausation.Middleware(handler))`. It stores the method and route template only. Include the method in the pattern: without it, the client chooses the stored method name. A causation provider that handles the call replaces this entry.
- For shared **payload** properties pass `chronicle.WithEventEnrichers(func(ctx context.Context, ref events.TypeRef, c *events.EventContent) error { if ref != assigned.Ref() { return nil }; return c.Set("dock", resolvedDock(ctx)) })` at construction. Callbacks run in order on declared serialized properties, not the original struct. `Get` reads raw JSON; `Remove` requires an omittable field. Subject selection precedes enrichment.

For which Go field types a payload may hold, how they are stored, and opt-in enum and interface codecs, read [field shapes](go-payloads.md).

## Coordinate writes

- `seq.AppendMany(ctx, source, []any{arrival, fact})` writes an ordered atomic single-source batch. For mixed sources use `entries := []eventsequences.Entry{{Source: source, Event: fact}, {Source: other, Event: arrival}}` then `seq.AppendBatch(ctx, entries)`. Each entry can specify `Route`, `EventSource`, `Subject`, `Occurred`, `Tags`, `NamedTags`. Batch-wide options: `WithBatchCorrelation(id)`, `WithBatchTags("dispatch")`, `WithBatchNamedTags(pair)` in `eventsequences`. Check operation error and `result.Err()`; positions follow input order.
- When a decision depends on earlier state, use `history, err := seq.ReadHistory(ctx, source, filter)`; after checking the error decide from `history.Events` and append with `eventsequences.WithScope(history.Scope())`. For mixed sources use `eventsequences.WithScopes(eventsequences.LabeledScope{Label: "delivery", Scope: history.Scope()})`; independent protected scopes can check a decision with no output events. `seq.ResolveScope(ctx, dimensions)` resolves policy now, not at the time of a previous read. See `cratis-chronicle-protect-decision`.
- Freeze serialized entries with `snapshot, err := seq.PrepareBatch(ctx, entries)` then `seq.AppendPreparedBatch(ctx, snapshot)` after checking preparation. This preserves bytes; it does not verify a stored event.
- `unit, owner, err := transactions.Begin(ctx, seq)` creates a unit tied to one sequence. Propagate `ctx = transactions.WithUnitOfWork(ctx, unit)`; participants retrieve it with `transactions.FromContext(ctx)` and call `unit.Stage(ctx, entries)` (optional labeled scopes). Check staging errors; snapshots aren't persisted until `owner.Commit(ctx)`. Inspect commit error and batch result **before writing an HTTP response**. Only the owner commits or calls `owner.Rollback()`; neither rollback nor an unknown commit outcome justifies repeating an immediate append. `unit.State()` is `transactions.Open`, `Completing`, `Committed`, `Rejected`, `OutcomeUnknown` or `RolledBack`; after completion read `unit.Result()`, `IsSuccess()`, `GetConstraintViolations()`, `GetConcurrencyViolations()`, `GetAppendErrors()` and `TryGetLastCommittedEventSequenceNumber()`. `unit.OnCompleted(callback)` runs once at completion. Staging on a finished unit returns `transactions.ErrCompleted` (or `ErrCompleting` during commit): begin a new unit, never reuse one.
- Subscribe locally with `off := seq.OnAppend(func(n eventsequences.AppendNotification) { ... }); defer off()`. For process-local attribution use `eventsequences.WithOrigin(ctx, eventsequences.NewOrigin())`; not durable metadata. Use a reactor for durable processing.
- `op, err := seq.AppendWithMetadata(ctx, source, fact)` (or `AppendManyWithMetadata` / `AppendBatchWithMetadata`). After checking `err` and `op.Result().Err()`, inspect both the completion result and error from `op.WaitForCompletion(ctx, store.Observers(), timeout)`. Timeout doesn't undo acceptance.
- Schedule a later fact with `res, err := seq.ScheduleAppend(ctx, key, due, source, fact)`; check `err`, then `res.IsScheduled()`. `seq.CancelScheduledAppend(ctx, key)` cancels while pending (`IsCancelled()`); `seq.GetScheduledAppend(ctx, key)` returns the schedule and whether it exists; `seq.GetScheduledAppends(ctx, query)` lists them. To commit a schedule with the deciding events use `seq.AppendBatchWithSchedules(ctx, entries, []eventsequences.ScheduledEntry{{Key: key, Due: due, Entry: entry}})` or `unit.StageSchedules(ctx, scheduled...)` in a unit of work.

## Correct and inspect history

Prefer `seq.Append(ctx, source, correction)` for a later decision. `seq.Compensate(ctx, position, withdrawal)` appends a declared compensation linked to the original; don't override its source, stream or subject. Check both append outcomes as above. For content recorded wrongly, `seq.Revise(ctx, position, replacement)` takes a value of the same registered event type as the original (same type ID) and keeps the original and earlier revisions. It has no reason field: set the approving actor with `metadata.WithIdentity(ctx, actor)` and add a non-sensitive reason or approval reference with `metadata.WithCausation(ctx, metadata.Causation{Occurred: ..., Type: ..., Properties: map[string]string{...}})` before the call. A nil error means accepted, not applied: report the correction as pending, or wait under a bounded deadline until the event's `Revisions` show it; an unchanged read right after the call is not a refusal. A repeated `Revise` adds another revision. `seq.CompleteStream(ctx, "Transit", "leg-3")` returns the completion position and error; it returns `eventsequences.StreamAlreadyCompleted` or `DefaultStreamCannotBeCompleted` (match with `errors.Is`) when refused. `*eventsequences.MutationOutcomeUnknownError` (match with `errors.As`) from `Revise`, a redaction, `Copy` or `CompleteStream` means the change may have been applied: read the history before deciding, never repeat blindly.

Erase with `seq.Redact(ctx, position, reason)` or `seq.RedactForEventSource(ctx, source, reason, assigned.Ref().ID)` (omit type IDs for the whole source). `seq.Copy(ctx, source, target, assigned.Ref().ID)` submits a job, not a completed copy; omit type IDs for all types.

`ReadSource` also accepts `SourceType`, `StreamType`, `StreamID`; empty or default route sentinels don't narrow. `seq.ReadFrom(ctx, position, eventsequences.FromFilter{SourceID: &source})` starts inclusively; optional `EventTypes` matches IDs across generations. Rows expose context, JSON, original and generational content and revisions when available. `seq.HasEvents(ctx, source)` tests existence. `seq.Next(ctx)` doesn't reserve a position. `seq.Tail(ctx, eventsequences.TailFilter{})` and `seq.TailForObserver(ctx, []events.TypeRef{assigned.Ref()})` return position, presence and error; absence isn't position zero. `events.First` is zero and a real position. `events.Unavailable`, `events.Max` and `events.BeforeFirst` are reserved values, not positions (the largest real position is `BeforeFirst - 1`, not `Max`); test with `IsActualValue()` before storing, comparing or passing a number on, and never use a reserved value as an exact expected position. For arithmetic use `Next()`, `Add(n)` and `Subtract(n)` and check the returned error: leaving the valid range returns `Unavailable` with `events.ErrSequenceNumberRange`, and a reserved value is returned unchanged, so `BeforeFirst.Next()` is not `First`.

## Import and seed

- One-shot historical import: `result, err := seq.Import(ctx, eventsequences.ImportEntries(entries))` or supply a lazy `iter.Seq2[eventsequences.Entry, error]`. Entries can carry `Generation`, `SourceSequenceNumber`, `Occurred`, `CorrelationID`, `Causation`, `CausedBy` and a stable `IdempotencyKey`; new positions are assigned. Check `State`, `EventsStaged`, `EventsCommitted`, `AlreadyAppended`, `FirstSequenceNumber`, `LastSequenceNumber`, `RejectedCount`, indexed `Rejections` and `FailureReason` as well as `err`.
- Pass `eventsequences.WithOnInvalid(eventsequences.SkipInvalidEvents)` only when partial acceptance is intended (default rejects invalid input without committing). `WithMaxEventsPerChunk(n)` caps the kernel limit; `WithMaxChunksInFlight(n)` defaults to four; `WithMaxChunkAttempts(n)` defaults to five. `WithImportProgress(report)` provides best-effort one-shot progress. `WithoutWaitingForCommit()` returns after submission rather than final commit.
- `s, err := seq.BeginImport(ctx)` (or supply `eventsequences.WithImportID(id)` with an ID from `eventsequences.NewImportID()`); persist `s.ID()` as text and restore it with `eventsequences.ParseImportID(text)`. Check `s.Add(ctx, iterator)` before `s.Complete(ctx)`; a partial chunk may remain buffered until completion. `s.Progress(ctx)` polls; `s.ObserveProgress(ctx, report)` watches; `s.Abandon(ctx)` stops rather than completes. After interruption, `s, err := seq.ReattachImport(ctx, id)` and resume input **after** `s.EventsAcknowledged()` contiguous entries. `*eventsequences.ImportCouldNotBeginError` reports a refused begin or reattach (`errors.Is(err, eventsequences.ErrImportNotFound)` for an unknown ID); `*eventsequences.ImportChunkRefusedError` names the refused `ChunkIndex` and `Reason`; `eventsequences.ErrImportAbandoned` follows `Add` or `Complete` after `Abandon`. `State` is `ImportOpen`, `ImportStaging`, `ImportValidating`, `ImportCommitting`, `ImportCompleted`, `ImportFailed` or `ImportAbandoned`; `state.IsTerminal()` tells whether it can still change.
- Before connecting register `chronicle.RegisterSeederFunc(registry, func(b *seeding.Builder) error { seeding.For(b.ForNamespace("demo"), "delivery-37", DockAssigned{Dock: "A2"}); return nil })` and check the registration error. `RegisterSeeder(registry, seeds)` accepts a type implementing `Seed(*seeding.Builder) error`; `RegisterSeederFactory` supports scoped construction. No I/O or retained builders. `seeding.For(b, source, facts...)` takes homogeneous facts; `b.WithStream("Transit", "leg-3").ForEventSource(source, arrival, fact)` mixes registered types. Root builder is global, not scoped to the handle's namespace. Keep occurrences and routing stable across startups: matching seeds aren't appended again, removing declarations doesn't erase history.
- Explicit bootstrap: `batch, err := store.PrepareSeeds(seeding.Func(seed))`, then `batch.Register(ctx)` after checking preparation. Failure retains pending entries; success consumes them, without rerunning the callback.

## Not supported in this SDK

- No keyed batch append, single-event preparation or stored-content comparison. For one retry-safe event use `AppendOnce(ctx, key, source, event, options...)` from the first attempt; a kernel without the capability returns `chronicle.ErrUnsupported`. Otherwise reconcile in the same history; neither correlation nor an import key makes other writes retry-safe.
- No grouped operation builder: accumulate, inspect or clear a slice of entries before `AppendBatch`. No automatic request-response completion: own the commit boundary explicitly.
- No audience declarations or field-derived routing: validate audience in application code, pass routes explicitly, and authorize independently. For shared named tags use `events.WithAmbientTags(ctx, tags...)` (an ambient `audience` applies only on the outbox) or the client option `chronicle.WithEventTagEnrichers(...)`.
- No source-definition lookup/watch (`Observe` returns unsupported): share the writer's registered definition rather than discovering routes at runtime.
- No expected-tail closure overload, closed-scope query/list or manual reopen: use a service supporting the required closure operation, not an unchecked close after a separate read.
- No metadata-only lookup or erased-properties read: inspect context from scoped full reads where authorized, or use an owning service for restricted content. To browse, use `ReadPage(ctx, eventsequences.ForwardPage(nil, 100, filter))` or `ReadLatest(ctx, 100, filter)`, at most 1000 events per page; continue from `page.Next`. `PageFilter.Tags` matches ordinary tags, not named tags.

# Guard a decision in Go

## Contents

- Guard a decision made from source history
- Model reads on a preflight-admitted deployment only
- Arc command decisions
- Diagnose refusal versus conflict
- Not supported in this SDK

The Go client's model-based decision reader requires a successful preflight, a model shape that passes admission, and a server and protocol that both report a Chronicle release at or above the supported minimum on the supported major (a `-development` image counts as its release; a newer minor passes). A read can fail in three distinct ways. Model shape admission runs first, locally and without contacting the server: an inadmissible model returns a `*readmodels.DecisionReadRefused` carrying the model and a reason. An admitted model then needs the connection: a failed preflight returns its own compatibility or transport error. When preflight succeeds but the kernel is older, on another major or reports an unparseable version, the error wraps `chronicle.ErrUnsupported`. Match each with `errors.As` or `errors.Is`; do not treat them as one condition. If the kernel is too old, send the intent to a compatible writer that both decides and commits, or use an explicit history-based guard if it covers every fact. `WithSkipCompatibilityCheck` does not enable model reads. An Arc command reads through the same reader, so the same admission applies there. Names below are illustrative; SDK subpackages are under `github.com/cratis/chronicle.go` (root import `chronicle`).

## Guard a decision made from source history

Use the same `store.EventLog()` for the read and append. Register the event types on the client's registry. Here `bay` is an `events.SourceID`, and `occupancyTypes` contains the registered `events.TypeRef` values for **both** claims and releases. The application's `occupied` fold must process the returned history in order and propagate decoding failures.

```go
seq := store.EventLog()
h, err := seq.ReadHistory(ctx, bay, eventsequences.SourceFilter{EventTypes: occupancyTypes})
if err != nil { return err }
busy, err := occupied(h.Events)
if err != nil { return err }
if busy { return ErrBusy }
r, err := seq.Append(ctx, bay, BayClaimed{}, eventsequences.WithScope(h.Scope()))
if err != nil { return err } // retain disposition when resolving uncertain outcomes
return r.Err()
```

- `h.Scope()` copies the actual read filter and `Exact(lastPosition)` or `NoMatchingEvent()` for empty history. Exact rejects later matching events, not unrelated later positions. Position zero is real. Neither `ReadSource` alone nor a new `Tail` after folding supplies this read boundary.
- For route-specific history, use `SourceFilter{SourceType: kind, StreamType: stream, StreamID: id, EventTypes: refs}`. Route the append independently with `WithRoute(eventsequences.Route{SourceType: kind, StreamType: stream, StreamID: id})`. A guard filters history; it does not route the new event.
- For an independently justified predicate, use `eventsequences.Scope{Expectation: eventsequences.NoMatchingEvent(), Filter: eventsequences.ScopeFilter{SourceID: &bay, SourceType: &kind, StreamType: &stream, StreamID: &id, EventTypes: refs}}`. Omit only dimensions not used by the decision. Use `eventsequences.Exact(position)` for an observed boundary; `eventsequences.NoCheck()` only for deliberately unconditional appends.
- `seq.AppendMany(ctx, bay, values, eventsequences.WithScope(h.Scope()))` shares one check across same-source events. For multiple dependencies use `seq.AppendBatch(ctx, entries, eventsequences.WithScopes(bayCheck, carrierCheck))` where e.g. `bayCheck := eventsequences.LabeledScope{Label: string(bay), Scope: h.Scope()}`. Labels must be nonblank, unique and equal any narrowed source ID. No event is needed for a dependency's label. Handle both operation error and result as above.
- Without explicit scopes the default resolves the source and route at dispatch. `seq.ResolveScope(ctx, filter)` applies the configured strategy to explicit dimensions and resolves the tail now; `eventsequences.Resolve()` requests matching-tail resolution. `seq.Tail(ctx, eventsequences.TailFilter(filter))` returns position, found flag and error. None reconstruct an earlier decision boundary.
- Configure client options at dial: `chronicle.WithCheckFirstAppendIntoAScope(true)` turns an empty resolved tail (unchecked by default) into checked absence. Explicit absence, position and no-check win. `chronicle.WithDefaultConcurrencyStrategy(strategy)` supplies `GetScope(context.Context, *eventsequences.Sequence, eventsequences.ScopeFilter) (eventsequences.Scope, error)`; honor cancellation and concurrent calls. Explicit scopes bypass strategy selection.

## Model reads on a preflight-admitted deployment only

Before dialing, register events with `chronicle.RegisterEvent[BayClaimed](registry)` and the model with `model, err := chronicle.RegisterReadModel[Bay](registry)`. Register its projection, for example `registry.AddProjection(projections.ModelBound(model, projections.Passive()))` for a tagged model, checking every error. Pass `chronicle.WithRegistry(registry)` at dial. The schema key must actually be `id` or `Id`, string or UUID; the `chronicle:"key"` field tag does not rename it.

`reader := readmodels.DecisionsFor(store.ReadModels(), model)` selects one active or passive event-log projection. `a := reader.Admit()` reports `a.IsAdmitted` and `a.Reason` locally, without proving runtime agreement. Use finite registered `From` and `RemovedWith` dependencies, including all removals. Root `All` mappings can operate over this finite set. Handler, parent and `All` keys must be omitted or `$eventSourceId`. No unresolved generations or comma-containing event IDs. Supply an unpadded, nonblank `readmodels.Key`, not `*` or a value containing `#`; UUID text must be canonical lowercase and hyphenated.

```go
// In a function returning (result eventsequences.BatchResult, err error):
unit, owner, err := transactions.Begin(ctx, store.EventLog())
if err != nil { return result, err }
defer func() { err = errors.Join(err, owner.Rollback()) }()
read, err := reader.Get(transactions.WithUnitOfWork(ctx, unit), key)
if err != nil { return result, err }
if read.Instance.Exists && read.Instance.Value.Occupied { return result, ErrBusy }
err = unit.Stage(ctx, []eventsequences.Entry{{Source: events.SourceID(key), Event: BayClaimed{}}})
if err != nil { return result, err }
result, err = owner.Commit(ctx)
if err != nil { return result, err }
return result, result.Err()
```

`Get` needs a participant; it does not create one. Absence enrolls a guard too. Alternatively `read, err := reader.GetDetached(ctx, key)` does not enroll: after checking `err`, use `err = unit.Enroll(read.Token)` and stop on failure. First successful enrollment binds every token copy permanently to that owner, even after rollback. Zero tokens, different client/store/namespace/sequence, changed catalog epoch or connection generation, colliding scopes and terminal units are refused.

Only share the participant; keep the owner at the request boundary. Reads for one source merge at the earliest boundary with the union of dependencies. Protected commits add no automatic effect-source scopes. Supply independent explicit checked scopes via `unit.Stage(ctx, entries, check)` if needed; colliding labels, unchecked and unresolved scopes are refused. With an enrolled read but no events, `owner.Commit(ctx)` validates the guards in a single plain batch without dummy events; an entirely empty unit validates nothing.

## Arc command decisions

When the write is an Arc command, let the command own the read and its commit instead of passing a participant by hand. With the Chronicle integration installed on the builder, certify it once: `decisions, err := sdk.EnableDecisions(builder, adapter)` (`sdk` is `github.com/cratis/arc.go/integrations/chronicle/sdk`). Register the command with `commands.WithProtectedDecisions[ClaimBay]()` paired with `commands.WithoutModelValidation[ClaimBay]()`. In the provide step of `commands.Prepare`, call `d, err := sdk.ReadDecision(ctx, inv, decisions, model, readmodels.Key(c.BayID))`, propagate the error and return `commands.Provided(d)`. The handler receives the `*sdk.Decision[Bay]` and branches on `d.Instance().Exists` and `.Value`.

- Arc verifies the evidence after the provide step and before the handler, and the integration enrolls it on the command's own event-log transaction. A competing append of a dependency event for that key rejects the whole batch: the command is not committed and carries a concurrency-violation validation result. Read again and resubmit. An unknown commit outcome is never retried for you; reconcile it first.
- Repeated reads of one model and key in a command share one fold and one enrollment. Validate-only execution skips the provide step and enrolls nothing.
- `commands.WithUnprotectedDecisions[C]()` makes `sdk.ReadDecision` return an advisory snapshot: `d.IsProtected()` is false and nothing is enrolled. Use it for display-only reads, never as a fallback for a refused protected read. On an unmarked command the read is refused with `commands.ErrDecisionProfile`.
- Protected refusals wrap `commands.ErrDecisionRead` and keep their cause, so `errors.As` still finds `*readmodels.DecisionReadRefused`. If a failed enrollment is ignored and events are still returned, the transaction is rolled back.

## Diagnose refusal versus conflict

- Use `errors.As` with `*readmodels.DecisionReadRefused` for `Reason` (shape/key, definition disagreement, incomplete or ahead fold); `errors.Is(err, chronicle.ErrUnsupported)` for capability refusal. Neither authorizes an unguarded write. Keep model definitions and existing history stable: agreement checks do not atomically bind revisions.
- Check `result.Disposition`, operation error, `result.Err()` and, for protected commits, `result.ConcurrencyCheckPerformed`. A confirmed commit with an unsupported-check error must not be retried. Reconcile unknown outcomes before retrying. On confirmed concurrency rejection inspect `result.ConcurrencyViolations` (`SourceID` label, `Expected`, `Actual`); `unit.GetDecisionConflicts()` maps labels back to enrolled model/key pairs. Re-read and decide again, never replay the stale batch. Constraint violations and append errors are separate diagnostics.

## Not supported in this SDK

- Reducer, joined, child/nested, property-keyed or open-ended decision models; stream admission, per-stream model declarations and stream-specific decision tokens. Use a complete explicit history fold and scope where representable, otherwise delegate the whole command.
- A decision description exposing delivery/dependency details, or a public enrollment-presence query. Inspect local admission and track successful enrollments in the owner instead.
- Validators and command operations taking part in a protected decision: a protected Arc command admits neither model nor custom validators. Put every acceptance check in the handler, on the decision's instance.
- A middleware early-completion feature or a strict immediate-append prohibition. Outside an Arc command, pass the participant explicitly, keep direct sequence handles away from helpers, and commit before sending success.
- Passing a detached token directly as an append option. Enroll it on the same target's participant; a hand-built scope is not a decision token.

# Fold events into a Go read model

## Contents

- Choosing the input and storage mode
- Receiver activation and replay lifecycle
- Batch delivery
- Inspection and recovery
- Not supported in this SDK
- Store reducer state in an external service

Use `github.com/cratis/chronicle.go` (import alias `chronicle`) and its `events`, `reducers`, `observation` and `readmodels` subpackages. The names below are illustrative. This model retains a probe's peak reading, even if later readings are lower:

```go
type SampleTaken struct { Level int `json:"level"` }
type ProbeRetired struct{}
type Peak struct {
    ID string `json:"id"`
    Level int `json:"level"`
}

func sample(_ context.Context, e SampleTaken, prior *Peak, ec events.Context) (*Peak, error) {
    if prior != nil && prior.Level >= e.Level { return prior, nil }
    return &Peak{ID: string(ec.SourceID), Level: e.Level}, nil
}
func retire(context.Context, ProbeRetired, *Peak, events.Context) (*Peak, error) {
    return nil, nil
}

func register(r *chronicle.Registry) (readmodels.Model[Peak], error) {
    var model readmodels.Model[Peak]
    if _, err := chronicle.RegisterEvent[SampleTaken](r); err != nil { return model, err }
    if _, err := chronicle.RegisterEvent[ProbeRetired](r); err != nil { return model, err }
    model, err := chronicle.RegisterReadModel[Peak](r)
    if err != nil { return model, err }
    return model, chronicle.RegisterReducerHandlers(r, model, "probe-peak",
        []reducers.Handler{reducers.On(sample), reducers.On(retire)})
}
```

Call `register` on `chronicle.NewRegistry()` before `chronicle.Dial`; include `chronicle.WithRegistry(r)` alongside the client connection options. Open `client.EventStore(ctx, "telemetry")` and keep the client connected; close it on shutdown. Check all errors. Registration is not a caught-up acknowledgement. `readmodels.For(store.ReadModels(), model).Get(ctx, "probe-7")` reads materialized state by source ID. Inspect `Exists` before `Value`. A nil prior means absent; returning `nil, nil` deletes, whereas returning an error fails the fold without storing partial state. Use `ec.SequenceNumber` and `ec.Occurred` for recorded position and time.

## Choosing the input and storage mode

Pass the following options to the **same** registration, only as needed:

- `reducers.WithEventSequence("measurements")` selects a named sequence. Normally the event log is used, with an inbox inferred for events attributed to a foreign store. `reducers.WithEventLog()` explicitly forces the event log instead of inference. `reducers.WithSourceStore("sensors")` explicitly selects that store's inbox; do not combine it with an explicit sequence.
- `reducers.WithTags("telemetry")` labels the observer. To restrict active delivery use `reducers.WithEventTagFilter("ambient", "surface")` (either event tag), `reducers.WithEventSourceType("Probe")` and/or `reducers.WithEventStreamType("Calibration")`. Different filter categories intersect. Stream type is not stream ID.
- `reducers.WithGenerationDelivery(events.Pinned)` requests the declared generation instead of compatibility mode. Select one registered generation per event ID per reducer. Historical protected shapes are not supported; fold the current representation instead.
- `reducers.WithVersion("peak-rule-b")` changes the definition fingerprint. Change the marker when changing fold or replay callback logic: method bodies are not fingerprinted.
- Active maintenance is the default. `reducers.WithActive(false)` disables maintenance without enabling on-demand folding. For on-demand reads, use `reducers.Passive()` or declare the model with `readmodels.Passive()` at registration. `reader.Get(ctx, key)` then reads and folds source/type history locally without a sink. These reads do **not** apply active observer metadata filters. Do not use them as concurrency tokens.
- For one key's history, `reader.GetSnapshots(ctx, key)` folds the source's events locally, for passive and materialized reducers, and returns one snapshot per correlation. `Removed` is true when the reducer left no model after that group; `Instance` is then the zero value. Events of one correlation are grouped even when others lie between them, so the last snapshot can differ from the current state: read that with `Get`. Protected events and unknown event generations are refused with `chronicle.ErrUnsupported`. A fold error discards all snapshots.
- For a historical collection, `n := events.Count(50); page, err := reader.GetAll(ctx, &n)` where `reader := readmodels.For(store.ReadModels(), model)`. The count bounds matching events globally **before** grouping, not events per source or a sequence position. `page.ProcessedEventsCount` includes events for instances later removed.

## Receiver activation and replay lifecycle

Instead of the callback registration, use a named receiver when a fold needs scoped services:

```go
type PeakFold struct{}
func (*PeakFold) Record(ctx context.Context, e SampleTaken, p *Peak, ec events.Context) (*Peak, error) {
    return sample(ctx, e, p, ec)
}
func (*PeakFold) Retire(ProbeRetired, *Peak) *Peak { return nil }
// After registering events and model:
// chronicle.RegisterReducer[*PeakFold](r, model, func() *PeakFold { return &PeakFold{} },
//     reducers.WithID("probe-peak"))
```

Exported method names are descriptive; the event parameter selects dispatch (`E`, `*E` or a nonempty event interface). Leading `context.Context`, trailing `events.Context` and the `error` result are optional. Value current `M` loses the distinction between absent and zero; a value result cannot delete. Use `WithID` on the receiver to avoid the default package-qualified type name changing on rename. `reducers.WithHandler(reducers.On(sample))` supplies an explicit handler option; don't register overlapping handlers. A factory may take context then resolved dependencies (or scope) and return the receiver with an optional error. Configure `chronicle.WithServices(scopeFactory)` at client creation; use `reducers.WithLogger(logger)` for a reducer-specific `*slog.Logger` instead of the default. Don't put mutable model state on the receiver.

Use `reducers.WithReplayCallbacks(reducers.ReplayCallbacks{BeginReplay: begin, EndReplay: end, BeginReplayPartition: beginKey, EndReplayPartition: endKey})` for auxiliary resources. Supply only needed functions: whole-observer callbacks are `func(context.Context) error`; keyed ones add `events.SourceID`. Honor cancellation; callback errors fail the operation. The receiver alternative is to implement `reducers.ReplayNotifier` (`BeginReplay`/`EndReplay(ctx) error`) for reducer-wide replay or `reducers.PartitionReplayNotifier` (`BeginReplayPartition`/`EndReplayPartition(ctx, events.SourceID) error`) for partition replay. Each interface needs both methods of its pair; an invalid signature fails at `NewClient`. A callback cannot replace a receiver method for the same notification.

## Batch delivery

Replace **all** individual handlers with one `reducers.OnBatch(foldPage, observation.Observes[SampleTaken](), observation.Observes[ProbeRetired]())`. For a receiver use `reducers.WithBatchMethod("FoldPage", observation.Observes[SampleTaken](), observation.Observes[ProbeRetired]())`. The list is the entire subscription; an observed interface can select multiple registered types.

```go
func foldPage(ctx context.Context, b *observation.EventBatch, p *Peak, page observation.BatchContext) (*Peak, error) {
    for _, item := range b.All() {
        switch e := item.Event.(type) { // decoded value, not pointer
        case SampleTaken:
            var err error
            p, err = sample(ctx, e, p, item.Context)
            if err != nil { return nil, err }
        case ProbeRetired:
            p = nil
        default:
            return nil, fmt.Errorf("unexpected payload %T", e)
        }
    }
    return p, nil
}
```

`b` is one ordered source; `page.Origin`, `Partitions`, `EventCount`, `FirstSequenceNumber`, `LastSequenceNumber` and `Deadline` describe the enclosing page. Use `ctx` for cancellation. For a bad entry use `b.FailEvent(item.Context, err)` or `b.Fail(key, err)`; for temporary unavailability **only if** `page.CanDefer`, use `b.DeferEvent(item.Context, time.Second)` or `b.Defer(key, time.Second)`. Check the reporting error and stop folding: an accepted failure or deferral discards the entire partition result. `reducers.WithMaxConcurrency(4)` bounds simultaneous partition folds per page (default CPU count, minimum one); each partition gets its own scope.

## Inspection and recovery

Use `ops := store.Observers()`, `id := observation.ID("probe-peak")` and the reducer's actual sequence `seq`. `ops.List(ctx)` lists observers; `ops.Get(ctx, id, seq)` inspects progress; `ops.FailedPartitions(ctx, id)` distinguishes failure from lag. After a successful append use `result.WaitForCompletion(ctx, ops, timeout)` and check the error and `IsSuccess()`; inspect `FailedPartitions()`, `TimedOut()` and `OutstandingObservers()` otherwise. For a rebuild, `job, err := ops.Replay(ctx, id, seq)` then `job.WaitForCompletion(ctx, timeout)`; check the job outcome. `ops.ReplayPartition(ctx, id, seq, key)` rebuilds one partition; `ops.RetryPartition(ctx, id, seq, key)` retries after fixing its failure. `ops.FastForward(ctx, id, seq)` deliberately skips outstanding history without repairing state. `store.UnregisterReducer(ctx, id)` stops local streams, not kernel state or passive reads; don't call it synchronously from the reducer itself.

## Not supported in this SDK

- Automatic self-reducing model discovery or a reducer middleware chain: explicitly register typed functions or a separate scoped receiver.
- Reducer page event, byte and delay settings: leave page formation to Chronicle; tune partition concurrency instead.
- Reducer sessions: use snapshots or a bounded collection fold for historical analysis, or the protected decision mechanism for writes.

## Store reducer state in an external service

The sink is declared on the reducer's read model type, so it works for a reducer as for a projection: `readmodels.WithExternalServiceSink(service, upsert, read)`. While a replay runs, the fold starts from empty state instead of reading the service; Replay is derived from the write operations unless stated: allowed when every one is idempotent (the author's per-operation statement; HTTP implies it from the verb, a gRPC write must state it), otherwise the reducer is non-replayable; `readmodels.DisallowReplay()` always makes it non-replayable and `readmodels.AllowReplay()` is refused over a write that is not idempotent. Declaration, service registration and refusals: `cratis-chronicle-project-view` (this SDK's reference, "Store the read model in an external service").

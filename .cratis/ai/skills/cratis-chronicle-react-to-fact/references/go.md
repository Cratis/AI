# React to a committed fact in Go

Use `github.com/cratis/chronicle.go` (`chronicle`) and its `reactors`, `events`, `eventsequences`, `observation` and `readmodels` packages. Names below are illustrative.

## Register and wait

```go
type ParcelDispatched struct{ Tracking string }
type Notices interface { Send(context.Context, string, string) error }
type Notify struct{ notices Notices }

func (n *Notify) Send(ctx context.Context, e ParcelDispatched, d reactors.Delivery) error {
    return n.notices.Send(ctx, e.Tracking, d.ID()+"#notice")
}

func register(r *chronicle.Registry, notices Notices) error {
    if _, err := chronicle.RegisterEvent[ParcelDispatched](r); err != nil { return err }
    return chronicle.RegisterReactor[*Notify](r, func() *Notify { return &Notify{notices} },
        reactors.WithID("parcel-notices"), reactors.StartAtTail(), reactors.OnceOnly("Send"))
}
```

Create `r := chronicle.NewRegistry()`, register **before** `chronicle.NewClient(chronicle.WithRegistry(r), connectionOption)` and check each error. Open `client.EventStore(ctx, "shipping", chronicle.WithNamespace(namespace))`; wait with `client.Ready(ctx)` using a deadline before appending. Readiness covers store handles already cached; connecting is not subscription readiness or proof of catch-up. Close the client on shutdown.

The exported method's event parameter, not its name, selects the input; an interface implemented by registered events can handle several types. Default ID is package path plus type name; preserve the deployed ID across moves. `StartAtTail()` is only for new registrations that must skip history. `OnceOnly("Send")` skips this method on replay, **not retry**. At the receiver, atomically deduplicate and perform the operation. `Delivery.ID()` joins observer, store, namespace, sequence, partition and position with `#`; if components may contain that separator, encode the individual fields unambiguously instead. Never acknowledge an unfinished send.

## Select inputs and handlers

- By default observe the event log, inferring an external inbox for registered foreign-origin types (`events.WithSourceStore("dispatch")`). Automatic subscriptions need the producer to publish. `reactors.WithSourceStore("dispatch")` explicitly selects that inbox even in the named store. Alternatively `WithEventSequence(seq)` or `WithEventLog()` fixes the sequence and suppresses automatic subscription provisioning; don't combine explicit sequence and source store. Don't add a manual subscription for an automatically provisioned source (a second ID forwards duplicate copies); with a fixed inbox sequence register exactly one (see `cratis-chronicle-publish-contract` where installed).
- `reactors.WithGenerationDelivery(events.Pinned)` selects the declared generation instead of compatibility delivery. `reactors.WithTags("shipping")` labels the observer. `WithEventTagFilter("priority", "express")` accepts either tag; combine with `WithEventSourceType("parcel")` and `WithEventStreamType("dispatch")` for AND across categories. By default neither type restricts inputs. `WithEventStreamID("notices")` sets only bare-output metadata.
- `reactors.RunsInBranch("name")` opts the reactor in for a branch; repeat it for more names. Without it the reactor does not run in a branch.
- For one callback use `chronicle.RegisterReactorHandler(r, "notice-counter", count)` where `count` is `func(context.Context, ParcelDispatched) error`. For several use `chronicle.RegisterReactorHandlers(r, id, []reactors.Handler{reactors.On(count), reactors.Returning(confirm)})` for **different** input types; `confirm` returns `(RegisteredFact, error)`. `reactors.WithHandler(reactors.On(count))` adds a callback to a factory registration. `store.UnregisterReactor(ctx, id)` stops and joins local processing; don't call it synchronously from its own handler.
- After the optional leading context and event, a method can accept `events.Context` (e.g. `SourceID`), `reactors.Delivery`, registered models or scoped services. A model pointer may be nil; an absent model requested by value fails. Default key is the triggering source. For another key supply `reactors.WithReadModelKey(func(ctx context.Context, e any, meta events.Context) (readmodels.Key, error) { return parcelKey(e) })` or implement `ResolveReadModelKey` with that signature. Reads may lag.
- Opt into service resolution with `chronicle.WithServices(scopeFactory)` on the client. Constructors may accept context then services and return the receiver or `(receiver, error)`. One scope/instance per received batch normally; `reactors.PerEvent()` isolates each event. `reactors.BatchFromContext(ctx)` returns batch coordinates and a presence flag. `reactors.WithLogger(logger)` overrides client diagnostics.
- Use `chronicle.RegisterReactorMiddleware(r, factory)` globally or `reactors.WithMiddleware(factory)` locally. Implement `Before(context.Context, reactors.Invocation) error` and `After` with the same signature. Registry middleware precedes local middleware. Before errors prevent handling; after errors are logged, not a way to fail an effect.

## Replay and results

`reactors.OnceOnly()` disables observer replay. With `reactors.Replay("Rebuild")`, the named method replaces the normal binding for its type on replay or contributes a replay-only type. Other ordinary bindings still run unless excluded. Callback equivalents: `reactors.On(count).OnceOnly()` and `reactors.Returning(rebuild).DuringReplay()`. For lifecycle work implement both `BeginReplay(context.Context) error` and `EndReplay(context.Context) error`, or both `BeginReplayPartition(context.Context, events.SourceID) error` and `EndReplayPartition` with the same arguments. Notifications activate separately; don't pair them through receiver fields.

Register every returned event type. A method may return nothing, `error`, an effect, or `(effect, error)`; nil means no effect, a non-nil error suppresses the result. A bare `return NoticeRequested{Tracking: e.Tracking}` appends to the triggering source's event log. For bare outputs, source/stream type options also set route defaults; receiver methods `GetEventSourceID() events.SourceID`, `GetEventStreamID() events.StreamID` (overrides static stream ID) and `GetSubject() *events.Subject` can supply routing and subject.

Return a slice/array of registered events for one ordered append. Use `eventsequences.Entry{Source: target, Event: notice, Subject: subject, Route: route}` for explicit metadata (also `EventSource`, `Tags`, `NamedTags`, `Occurred`, `Causation`). Do not set import-only fields. Return `[]eventsequences.Entry` or mixed bare events and entries in `[]any` for one atomic event batch. To protect several histories return, for example:

```go
return eventsequences.EventsWithConcurrencyScopes{
    Events: []eventsequences.Entry{{Source: target, Event: notice}},
    Scopes: []eventsequences.LabeledScope{{Label: string(target), Scope: eventsequences.Scope{
        Filter: eventsequences.ScopeFilter{SourceID: &target}, Expectation: eventsequences.Exact(last),
    }}},
}
```

Omitted source guards use automatic resolution; an unset expectation resolves the explicit filter. `NoMatchingEvent()` requires empty matching history; `NoCheck()` bypasses the check. Guards can protect histories with no output. Go rejects blank or duplicate labels; a narrowed source ID must equal the label.

### Return commands and custom effects

A handler can return a command, `(command, error)` or a slice of commands instead of executing it. Chronicle runs the value through a `reactors.SideEffectHandler` registered with `chronicle.RegisterReactorSideEffectHandler(r, h)` **before** `NewClient`, or with `reactors.WithSideEffectHandlers(h)` on one reactor. A declared result type no handler claims fails at `NewClient`. Extensions do not replace built-in event handling. All matching handlers run in registration order and their errors are joined; an error fails handling before acknowledgement, so Chronicle redelivers the event (the SDK itself never retries, and partial effects may already exist). Never execute effects in middleware `After`: its errors are only logged. Returned commands, command/event mixtures and external work are not one transaction with event appends, and completed effects can repeat on recovery: make the command idempotent, keyed by the delivery identity.

- **With Arc (default for commands):** `h, err := sdk.CommandEffects(runner, reflect.TypeFor[ReleaseParcel]())` from `github.com/cratis/arc.go/integrations/chronicle/sdk`; the type must be exactly the returned type. Runner setup is in `cratis-arc-invoke-command` (where installed).
- **Without Arc:** implement `CanHandleReturnType(reflect.Type) bool` (startup validation), `CanHandle(reactors.SideEffectContext, any) bool` and `Handle(context.Context, reactors.SideEffectContext, any) error`. `CanHandle` must only classify, with no I/O or mutation: every matching handler is selected before any effect runs. In `Handle` resolve scoped collaborators from `sctx.Scope` and read `sctx.Delivery` and `sctx.Context`. Claim only values you understand.

## Pages and operations

Bind an exported method via `reactors.WithBatchMethod("Index", observation.Observes[ParcelDispatched]())` or register `reactors.OnBatch(index, observation.Observes[ParcelDispatched]())`. Each type belongs to one method. The callback shape is:

```go
func index(ctx context.Context, b *observation.EventBatch, page observation.BatchContext) error {
    rejected, throttled, err := bulkIndex(ctx, b.Events())
    if err != nil { return err }
    for _, entry := range rejected {
        if err := b.FailEvent(entry.Context, entry.Err); err != nil { return err }
    }
    for _, source := range throttled {
        if !page.CanDefer { return errors.New("index unavailable") }
        if err := b.Defer(source, time.Minute); err != nil { return err }
    }
    return nil
}
```

Entries (`Event`, `Context`) are method-filtered and in sequence order, possibly across partitions. `page.Origin`, `Partitions`, `EventCount`, `FirstSequenceNumber`, `LastSequenceNumber`, `Observer`, `Store`, `Namespace`, `Sequence`, `Deadline` describe the whole page. Use the method context for cancellation. `Fail(source, err)` / `Defer(source, duration)` report from the partition's first entry; `FailEvent(meta, err)` / `DeferEvent(meta, duration)` preserve earlier progress. A returned error fails participating partitions. No effects returned from batch methods; other methods can repeat after partial failure. `page.Origin` is `observation.OriginLive`, `OriginCatchUp`, `OriginReplay`, `OriginRetry` or `OriginUnknown`. `Fail` and `Defer` return `observation.ErrPartitionNotInBatch` for a source the batch does not hold. A deferral is not a failure and does not count towards quarantine; against a kernel that cannot defer, the partition fails with `observation.ErrDeferralNotSupportedByKernel`. A registry that breaks a batch rule (a type reaching two methods, a batch method returning events, an observed type that is not registered) fails client construction with an error matching `chronicle.ErrInvalidConfiguration`. To call a batch method directly in a test, build its input with `observation.NewEventBatch([]observation.EventAndContext{{Event: e, Context: c}}, canDefer)` and read `batch.Outcomes()` afterwards.

Use `obs := store.Observers()`; `obs.Get(ctx, id, seq)` and `obs.FailedPartitions(ctx, id)` inspect before repair. After fixing the cause use `obs.RetryPartition(ctx, id, seq, partition)` or `obs.ClearPartitionQuarantine(ctx, id, seq, partition, true)` to clear and immediately retry (`false` clears without an immediate retry; automatic retries then resume on the normal retry schedule); `RetryPartition` also runs a partition quarantined after its automatic retries ran out, but keeps the spent retry budget: another failure quarantines it again. Clear the quarantine to get automatic retries back. `obs.ClearObserverQuarantine(ctx, id, seq)` clears observer-wide quarantine. Check returned errors and operation outcomes. `obs.Replay(ctx, id, seq)` returns a job handle; `obs.ReplayPartition(ctx, id, seq, partition)` targets one partition. `obs.FastForward(ctx, id, seq)` abandons backlog; it does not recover missed effects.

Outcomes to read: `RetryPartition` returns `observation.RecoveryStarted`, `PartitionNotFound`, `ObserverQuarantined`, `PartitionQuarantined` or `RecoveryAccepted`. `ClearPartitionQuarantine` returns `Outcome` (`QuarantineCleared`, `QuarantineNotFound`, `NotQuarantined`, `QuarantineAccepted`) and, when a retry was requested and the quarantine was cleared, `RetryOutcome`. `FastForward` returns `Outcome` (`FastForwarded`, `AlreadyAtTail`, `FastForwardReplaying`, `FastForwardNotAvailable`, `FastForwardAccepted`) with `PreviousNext` and `Next`. Current kernels answer every retry, clear and fast forward with the `*Accepted` value: queued as a job that reports the result; `PreviousNext` and `Next` are then unavailable. `obs.ClearFailedPartitions(ctx, id, seq)` asks the kernel to clear the observer's failed-partition records; a nil error acknowledges the command and repairs nothing.

To retire an observer permanently, stop every application that declares it, then `res, err := obs.Remove(ctx, id)`. Removal is **store-wide**, across all namespaces. `res.Outcome` is `observation.Removed`, `ObserverNotFound`, `ObserverActive` or `ObserverSubscribed`; the last two refuse the removal and `res.BlockingNamespace` names where. `obs.RemoveFrom(ctx, id, seq)` additionally refuses when `seq` is not the observer's stored sequence. Read-model data stays. `store.UnregisterReactor(ctx, id)` is different: it only stops this process's subscription.

## Changes to a view instead

Register the contributing events and model, then `chronicle.RegisterReadModelReactor[*Refresh](r, model, factory)` before constructing the client. Implement exported `Added`, `Modified`, `Removed` as needed, e.g. `Added(ctx context.Context, parcel *ParcelView) error`. Model arguments can also be values or slices. For callbacks use `chronicle.RegisterReadModelReactorHandlers(r, id, model, []reactors.ReadModelHandler{reactors.ReadModelOn(readmodels.Modified, refresh)})`; `WithReadModelHandler` adds one to a convention registration. `reactors.WithReadModelReactorID(id)` overrides type identity. `reactors.Materialized(window)` diffs keyed stored snapshots; nil window selects the first 50. Initial members count as additions. Use `reactors.WithReadModelWatchOptions(readmodels.WithWatchBuffer(messages, bytes))` to bound buffering, `WithReadModelErrorHandler(report)` or `WithReadModelLogger(logger)` for diagnostics. Dispatch failures don't retry; overload terminates the watch. Client preparation fails with `chronicle.ErrInvalidConfiguration` for a model with a None sink (passive ones included), and, without `reactors.Materialized`, for the model of a reducer registered with `reducers.WithActive(false)`. `store.UnregisterReadModelReactor(ctx, id)` stops it. Use facts for durable delivery.

## Not supported in this SDK

- No raw untyped event delegate: register typed callbacks for known event types.
- No per-reactor count/byte/delay or partition concurrency option: bound downstream bulk requests and service capacity without acknowledging early.
- No configurable effect epoch: don't rename the observer to force new effects; make changed business intent explicit and deduplicate at the receiver.
- No application occurrence/receipted-effect API: use a durable work queue with atomic receiver receipts for operational work rather than inventing domain history.
- No repeated concurrency guard labels: do not silently drop or merge them. If the required conditions cannot be represented with valid distinct labels, do not issue the append.

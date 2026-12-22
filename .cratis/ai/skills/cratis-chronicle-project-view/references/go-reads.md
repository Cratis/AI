# Read and operate a Go projection

`reader := readmodels.For(store.ReadModels(),model)` binds reads to the registered type. Always check errors before inspecting results.

```go
instance, err := reader.Get(ctx,"depot-1")
if err != nil { return err }
if instance.Exists { display(instance.Value) }
```

`Exists` distinguishes missing from a valid zero value. `LastHandled` can be nil. Neither is proof that a just-appended event has arrived, nor is this a safe basis for a guarded decision.

| Need | Call and outcome |
|---|---|
| Repeated reads for one key | `s, err := reader.NewSession(key)`; after success use `s.Get(ctx)` and close with `s.Close(ctx)` to dehydrate, not delete. |
| Command depends on the model | `r := readmodels.DecisionsFor(store.ReadModels(),model)`; use `r.Admit()`, `r.Get(ctx,key)` or `r.GetDetached(ctx,key)` under the decision-read workflow, not a session. See `cratis-chronicle-protect-decision`. |
| Collection/history | `reader.GetAll(ctx,nil)` for the collection, `reader.GetAll(ctx,&count)` with `count` of type `events.Count` for bounded replay. `reader.GetSnapshots(ctx,key)` returns the correlation-grouped history for one key; use `Get` for the current state, because the last snapshot can differ from it. `Snapshot.Removed` is always false for a projection. |
| Stored page | `page, err := reader.Materialized().GetInstances(ctx,&readmodels.Window{Skip:20,Take:10})`. A nil window selects the first 50; `Take:readmodels.UnlimitedInstances` has no page limit. Use the backing store for server-side filtering and sort. |
| Change feed | `sub, err := reader.Watch(ctx)`; after success `defer sub.Close()` and call `change, err := sub.Recv()` in a loop. Check `change.Type` and `change.HasValue`; a removed key need not include a value. This is not an initial collection. `chronicle.ErrUnsupported` refuses models with classified properties, models with a None sink (passive ones included; use `Get` or `GetAll`) and the model of a reducer registered with `reducers.WithActive(false)`. `readmodels.WithWatchBuffer(messages,bytes)` bounds buffering. Handle terminal errors and refresh state after a gap. |
| Initial and subsequent page snapshots | `sub, err := reader.Materialized().ObserveInstances(ctx,window)`; consume slices via `Recv()` and close. For a read-model reactor use `reactors.Materialized(window)` as an option to `reactors.DefineReadModel`: it reacts to differences between materialized snapshots instead of watching individual changes. |
| Release protected sink results | `reader.Release(ctx,value)` or `reader.ReleaseMany(ctx,values)` before using externally fetched records; use the returned values only on success. Not an authorization policy. |
| Wait after append | Append with `appended, err := store.EventLog().AppendWithMetadata(...)`; check `err` and `appended.Result().Err()` first (plain `Append` returns no completion handle). `done, err := appended.WaitForCompletion(ctx,store.Observers(),timeout)`; require `done.IsSuccess()` and inspect `TimedOut()`, `FailedPartitions()` and `OutstandingObservers()` on incomplete delivery. |
| Diagnose | `store.Observers().Get(ctx,id,seq)` reports observer state/position; `store.Observers().FailedPartitions(ctx,id)` identifies stopped partitions. Check the actual projection observer id and sequence. |
| Rebuild versus discard | `job, err := store.Observers().Replay(ctx,id,seq)` starts a rebuild; after success `job.WaitForCompletion(ctx,timeout)` waits for the job. `store.Observers().FastForward(ctx,id,seq)` skips backlog, **not** a repair. `store.ReadModels().ReplayProjection(ctx,model.Identifier(),n)` reads replayed entries, not an operational rebuild. |
| Ad-hoc declaration | `result, err := store.QueryProjection(ctx,pdl)` (or pass one sequence). This executes kernel PDL without registration/storage; inspect `result.ReadModelEntries` (JSON strings) and `result.Schema`. Use explicit targets or an inferred shape and multiplied amounts in the declaration, not Go callbacks. Results are bounded previews, not proof of complete history. Register graphs and query the graph sink instead. In text, set `automap` or `no automap` in a join’s `with` block to override its scope. Inspect `*projections.QueryError` for syntax diagnostics without logging unredacted declaration contents. |

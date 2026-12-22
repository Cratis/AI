# Enforce an append constraint in Go

## Reserve and release a code

Import `github.com/cratis/chronicle.go` as `chronicle` and use its `events`, `constraints` and `eventsequences` packages. Names are illustrative. Put the claim on the event and register the remover against its stable name:

```go
type CodeAssigned struct {
    Code string `json:"code" chronicle:"unique(name=\"PickupCode\")"`
}
type LockerEmptied struct{}

func lockerRegistry() (*chronicle.Registry, error) {
    r := chronicle.NewRegistry()
    _, err := chronicle.RegisterEvent[CodeAssigned](r, events.WithID("code-assigned"))
    if err != nil { return nil, err }
    _, err = chronicle.RegisterEvent[LockerEmptied](r, events.WithID("locker-emptied"),
        events.WithRemoveConstraints("PickupCode"))
    if err != nil { return nil, err }
    return r, nil
}
```

Pass `chronicle.WithRegistry(r)` alongside your connection options to `chronicle.Dial`; then obtain `client.EventStore(ctx, chronicle.StoreName("lockers"))`, checking both errors. Only registered events are scanned. A store-specific `WithRegistryForStore` replaces the default registry. Client construction freezes the declarations; the store registers event types then constraints and waits for acknowledgement. Reconnection repeats registration.

- Bare `chronicle:"unique"` names the rule after the Go field, not its JSON name. Tag top-level fields with the same explicit name to build a tuple in field order; use that name on another event to join the same rule. Optional directive arguments include `message=\"Code in use\"` and `sequences=[\"event-log\"]` inside the tag. The first nonempty property message wins. Sequence lists merge; any unrestricted declaration wins.
- For an occurrence instead, add `events.WithUnique(events.Unique{Name: "Handover", Message: "Already handed over", EventSequences: []events.SequenceID{events.EventLog}})` at event registration. Without `Name`, this uses the Go type name. Give alternatives the same name; the violating type's message takes precedence over the group's first nonempty message. Don't mix occurrence and property declarations under one name.
- `events.WithRemoveConstraints("PickupCode", "Handover")` can release both declared rules. Multiple remover events can name the same rule. Unknown names fail client preparation. To extend a derived claim, check the error from `r.ConfigureDeclaredConstraint("PickupCode", func(b *constraints.Builder) { b.IgnoreCasing() })`; don't rename it, mutate the registry, do I/O in the callback, or `AddConstraint` the same name.

## Define a composite or scoped rule explicitly

Instead of tags, register plain event types first and use their handles from **this registry**. Suppose codes are unique only within a depot, may change through either of two events, and one locker can retain several codes:

```go
rule, err := constraints.UniqueValues("DepotCode").
    On(assigned.Descriptor(), "depot", "code").
    On(relabelled.Descriptor(), "station", "newCode").
    WithMode(constraints.PerValue).
    IgnoreCasing().
    RemovedWith(emptied.Descriptor(), retired.Descriptor()).
    ForEventLog().
    WithMessage("Already reserved: {PropertyName}").Build()
if err != nil { return err }
if err := r.AddConstraint(rule); err != nil { return err }
```

- Use one `On` per event ID, with the exact serialized paths in corresponding tuple order (e.g. `"depot.id"` for a nested object). Bad paths fail `Build`. Default comparison is case-sensitive; ignoring case doesn't trim whitespace.
- Default `PerEventSource` replaces the owner's previous tuple; `PerValue` retains them all. Either permits the owner to reclaim its own tuple. `RemovedWith` accumulates remover types and releases **all** that source's claims in the matching sequence and scope.
- For a lifecycle instead, build `constraints.UniqueEventTypes(collected.Descriptor(), discarded.Descriptor()).WithName("Disposition").RemovedWith(restocked.Descriptor())`. Either occurrence excludes both until restock. A single descriptor enforces once-only. Default builder name is the first descriptor's persisted type ID. `On`, `WithMode` and `IgnoreCasing` are for value rules only.
- Add `b.PerEventSourceType()`, `b.PerEventStreamType()` or `b.PerEventStreamID()` only for dimensions that should separate otherwise competing claims. They combine on either kind; by default none are added. Source ID identifies ownership. No sequence selection means every sequence independently. `b.ForEventSequences(events.EventLog, events.Outbox)` adds specific sequences; repeated selections, including `ForEventLog`, form a union.
- Instead of static text, use `b.WithMessageProvider(func(v constraints.Violation) string { if v.Type == constraints.Unique { return "Reserved: {PropertyName}" }; return "" })`. The client invokes it per returned violation, possibly concurrently, then substitutes `{DetailKey}`. Empty preserves the kernel message; last message setter wins.

## Close a stream by event

Build `constraints.ClosesStream("order-finalized", finalized.Descriptor()).ReopenedBy(reopened.Descriptor()).Build()`, check the error and register it with `r.AddConstraint`. The default scope is source ID, stream type and stream ID; any `PerEvent...` call replaces it with the dimensions you select. `EventStreamIDFrom(path)` takes the stream ID from the payload; every closing and reopening event must have that path. Later appends are rejected with `constraints.StreamClosed`. Reopening removes only this declaration's closure, not a manual one. A kernel without the capability, or `WithSkipCompatibilityCheck`, fails registration with `chronicle.ErrUnsupported`. A unique event type is not a stream closure.

## Prepare and inspect definitions

Use `chronicle.RegisterConstraintFactory(r, []string{"DepotCode"}, factory, define)` only for dependency-based preparation: `define` takes a context and constructed dependency and returns `([]constraints.Definition, error)`. Declare the output identities up front, use the registry's own descriptors and check registration errors. Temporary factory output cannot retain a runtime message provider; use static text instead.

Inspect `store.Constraints()` for the store's prepared definitions, not as proof of kernel enforcement. For each definition, `Name()` and `Kind()` identify the rule; `Fields()`, `EventTypes()` and `RemovalTypes()` give its mappings; `Scope()`, `EventSequences()`, `Mode()` and `IgnoresCasing()` expose policy. `HasMessageProvider()` distinguishes callbacks from static text; `ResolveMessage(v)` renders a matching diagnostic. For tooling, `constraints.CompileDeclarations(catalog)` compiles without I/O, `rule.ToBuilder()` permits detached composition and `rule.Rebind(catalog)` maps declared fields into the same events' compiled naming policy. Ordinary client setup handles this automatically.

## Check the append, not just registration

In a disposable namespace append `CodeAssigned{Code: "A7"}` first to `"locker-1"`, then to `"locker-2"` on `store.EventLog()`. Require success on the first operation **and** its result. For the competing append:

```go
result, err := store.EventLog().Append(ctx, "locker-2", CodeAssigned{Code: "A7"})
if err != nil { return err } // Transport failure is not proof of rejection.
var collision *eventsequences.ConstraintError
if errors.As(result.Err(), &collision) {
    for _, v := range collision.Violations {
        if v.Type == constraints.Unique && v.ConstraintName == "PickupCode" {
            return errCodeAlreadyAssigned // application domain error
        }
    }
}
return result.Err()
```

Require the named rejection and no new history for the competitor. Append `LockerEmptied{}` to the **owner**, then verify the competitor succeeds. A rejected atomic batch writes none of its events. For diagnostics, `result.ConstraintViolations` includes `EventTypeID`, `SequenceNumber`, `Type`, `ConstraintName`, `Message`, `Details`; don't expose `Details[constraints.PropertyValue]`. `constraints.PropertyName` identifies the path. Preserve unfamiliar kinds rather than treating all rejections as duplicates.

Check `result.Errors` separately: when `result.Disposition == eventsequences.Rejected` and the only refusal is `eventsequences.ConstraintIndexUnavailable` (`errors.Is(result.Err(), eventsequences.ConstraintIndexUnavailable)`), back off and retry the unchanged request. Don't infer a safe retry from one recognized code among unknown diagnostics.

## Not supported in this SDK

- Value-specific removal: `RemovedWith` accepts event descriptors, not paths. If releasing all the owner's tuples is incorrect, have a supporting SDK own the definition.
- Application-level constraint reindex operation: have an operator request and monitor the rebuild for the correct store, namespace, sequence and rules. Re-registering an unchanged registry is not a rebuild; the kernel starts one itself only for a new property rule or one whose index-affecting definition changed (`references/operations.md`).

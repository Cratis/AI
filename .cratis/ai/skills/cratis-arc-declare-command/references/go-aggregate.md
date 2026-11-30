# Go: decide in a Chronicle aggregate

Use an aggregate when a command must decide against the state folded from one event source's own history and append in the same guarded commit. The default for a command remains returning events (see [the Go command reference](go.md)); for a decision that reads a projected or reduced model, use a protected decision read instead. Aggregates need the Chronicle integration installed on the builder with an event catalog and history reader, which the SDK adapter supplies.

`chronicle` below is the Arc integration package `github.com/cratis/arc.go/integrations/chronicle`.

```go
type Parcel struct {
    *chronicle.AggregateRoot
    Dispatched bool
}

var parcels, err = chronicle.DefineAggregate(
    func(root *chronicle.AggregateRoot) *Parcel { return &Parcel{AggregateRoot: root} },
    chronicle.OnAggregateEvent(func(p *Parcel, _ ParcelDispatched) error { p.Dispatched = true; return nil }),
)

type DispatchParcel struct {
    ParcelID string `json:"parcelId" arc:"key" validate:"required"`
}

err = commands.Register[DispatchParcel](builder, commands.Invoke(
    func(ctx context.Context, inv *commands.Invocation, c DispatchParcel) (commands.NoResponse, error) {
        parcel, err := parcels.Get(ctx, inv)
        if err != nil { return commands.NoResponse{}, err }
        if parcel.Dispatched {
            return commands.NoResponse{}, parcel.Failed("Parcel already dispatched", validation.Error)
        }
        return commands.NoResponse{}, parcel.Apply(ctx, ParcelDispatched{})
    }))
```

Check the `DefineAggregate` error at setup. Every applied event type must be registered with the Chronicle client, as for returned events.

## How it behaves

- The aggregate is a pointer to a struct that directly embeds `*chronicle.AggregateRoot`. `OnAggregateEvent` registers one handler per exact event struct; handlers are typed callbacks, never discovered by method name, and a second handler for the same event fails. A handler only folds state.
- `Get(ctx, inv)` resolves the aggregate from the command key, so the command needs a key. History is loaded once per root command, aggregate type, source and route.
- Loading enrolls the concurrency expectation: empty history requires that no matching event exists; otherwise nothing newer than the last loaded event may exist. A competing writer makes the commit fail with a `concurrencyViolation` finding. There is no retry.
- `Apply(ctx, event)` stages the event, then folds it into local state. A failing fold poisons the whole command even when the caller ignores the error.
- `Failed(message, severity)` records a finding. `validation.Error` blocks the commit; warnings and information do not.
- `IsNew()` reports whether the loaded history was empty; `Apply` does not change it.
- Staged events commit when the root command completes. Events of a historical generation need that generation's shape registered and a handler for it; an unknown generation or a missing handler fails explicitly.

## Options and rules

| Option | Effect |
|---|---|
| `OnAggregateEvent[A, E](func(A, E) error)` | Fold one event type into state. |
| `WithAggregateRoute[A](chronicle.Route{...})` | Override routing. The stream type defaults to the aggregate's simple type name. |
| `WithAggregateActivation[A](func(context.Context, A) error)` | Run once per root command, right after history is folded and the expectation enrolled. |

- Call `Get` again in every `Provide`/`Handle` stage and callback. A retained root expires with its callback, and an aggregate must not be used concurrently or kept beyond the command.
- Two aggregate types with different stream types, or different routes on one source, cannot share one command: the expectations conflict and the command fails before append. Use separate source IDs or one route.
- Edge case: `Commit(ctx)` finalizes early and returns `chronicle.AggregateCommitResult`. It commits everything the command has staged, not just this aggregate's events; later `Apply` or `Commit` fails with `chronicle.ErrClosed`. It is refused with `commands.ErrInvalidOperation` in a command declared with `WithOperations`; return or apply the events and let the command commit them. A later handler failure cannot undo an early commit.

## Not supported in this SDK

Aggregate snapshots, automatic migration of historical generations and generated aggregate parameters. Resolve the aggregate explicitly through its factory and register every stored generation.

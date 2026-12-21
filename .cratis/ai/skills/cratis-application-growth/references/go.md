# Growing a Cratis application in Go

Keep the registry and logical metadata stable when changing package paths. Check Chronicle identity, Arc identity and HTTP routes separately.

## Identity pinning and naming policy

- `chronicle.RegisterEvent[T](registry, events.WithID(...), events.WithGeneration(...))` declares the contract. Keep existing ID and generation when replacing the Go type.
- Use `reactors.WithID` and `reducers.WithID` when registering observers. Use their `WithEventSequence` only to select the intended input; preserve sequence and namespace on a move. `reducers.WithActive` controls active maintenance.
- `projections.WithIdentifier` and `projections.WithEventSequence` set a projection declaration's observer ID and input sequence.
- Register read models with `chronicle.RegisterReadModel[T]`; `readmodels.WithIdentifier` pins the model definition and `readmodels.WithContainerName` pins the physical name. For a renamed `ParcelSummary` type, pass the registered model ID (e.g. `parcel-summary`) and its existing container if they differ from what would be inferred. Neither option substitutes for the observer ID.
- Give each host a registry composed with `chronicle.NewRegistry` and supplied with `chronicle.WithRegistry` when dialing. A package existing on disk does not register its declarations. Check the registry and running store after extraction. For cross-store delivery use `store.Subscriptions().Subscribe(ctx, id, source, eventTypeIDs...)` and select that inbox; do not apply assembly-origin inference.

## Identity drift and orphan observers

Not supported in this SDK: the C#/Elixir registration drift policy — compare the registered IDs, scopes and schemas with the registry as a pre-move gate. Inventory and remove confirmed orphans through Chronicle MCP, Workbench, the CLI, or `store.Observers().List(ctx)` and `Remove(ctx, id)` (`RemoveFrom(ctx, id, sequence)` pins the sequence). Removal applies to every namespace in the store, is refused for active or subscribed observers and does not unregister local declarations; stop the declaring applications first.

## Slice location and routes

Give Arc artifacts stable logical `metadata.TypeName` values rather than inferring names from Go import paths. `metadata.Resolve` shows routes without starting the host; supply `metadata.Version` in the catalog and start from `metadata.DefaultOptions()`, not a zero-valued `metadata.Options`. A successful `Resolve` is not full hosted validation.

- Adjust `RoutePrefix`, `SegmentsToSkip`, `IncludeCommandName` and `IncludeQueryName` in route options together with client generation. Other endpoints of the same kind in the namespace after skipping (including explicit routes) restore the name suffix even if you disable it.
- Set `Command.Path` to retain a literal absolute route; it ignores prefix. `Query.Path` overrides `ReadModelPath` when non-nil; an empty non-nil query path chooses convention. Check validate-only and observable query clients too.
- Not supported in this SDK: C# port-scoped endpoint groups or assembly slice attributes — retain logical metadata and enforce the private access boundary in host/ingress composition.

## Dependency injection

With constructor service generation, prefer explicit interface pairs that point at the selected implementations. `matchIFoo: true` opts into same-package `IFoo`/`Foo` matching. Moving the implementation to another package breaks that match; use explicit pairs or register it in composition. Supply declared `existing` dependencies before generated `RegisterServices` and verify their actual lifetimes. A competing implementation can prevent convention binding even without a constructor.

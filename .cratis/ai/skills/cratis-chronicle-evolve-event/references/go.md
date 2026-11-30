# Evolve a Go event

## Register adjacent shapes

Names are illustrative. Import `github.com/cratis/chronicle.go` as `chronicle` and its `events` package. Keep both named, non-pointer struct types in the same registry. Preserve the old JSON names and schema. Here historical bin codes always have two slash-free components and all historical picks were manual.

```go
type StockPickedV1 struct {
    Bin string `json:"bin"`
    Item string `json:"item"`
    Status string `json:"status"`
}
type StockPicked struct {
    Aisle string `json:"aisle"`
    Shelf string `json:"shelf"`
    SKU string `json:"sku"`
    Status string `json:"status"`
    Method string `json:"method"`
}

func newClient() (*chronicle.Client, error) {
    r := chronicle.NewRegistry()
    current, err := chronicle.RegisterEvent[StockPicked](r,
        events.WithID("stock-picked"), events.WithGeneration(2))
    if err != nil { return nil, err }
    old, err := chronicle.RegisterEventGeneration[StockPickedV1](r, current, 1)
    if err != nil { return nil, err }
    recipe := events.Migration[StockPicked, StockPickedV1]{
        Upcast: func(b *events.MigrationBuilder[StockPicked, StockPickedV1]) {
            b.Split("Aisle", "Bin", "/", 0).Split("Shelf", "Bin", "/", 1).
                RenamedFrom("SKU", "Item").DefaultValue("Method", "manual")
        },
        Downcast: func(b *events.MigrationBuilder[StockPickedV1, StockPicked]) {
            b.Combine("Bin", "/", "Aisle", "Shelf").RenamedFrom("Item", "SKU")
        },
        MapValues: func(b *events.ValueMapBuilder[StockPicked, StockPickedV1]) {
            b.For("Status", "Status", events.ValueMapping{From: "ok", To: "confirmed"})
        },
    }
    if err := chronicle.RegisterEventMigration(r, current, old, recipe); err != nil {
        return nil, err
    }
    return chronicle.NewClient(chronicle.WithRegistry(r), chronicle.WithEventTypeGenerationValidation(true))
}
```

The historical handle inherits the current ID. For generation three, declare both historical handles against the current handle, then register edges 1→2 and 2→3. Both directions are mandatory; leave a callback body empty for pass-through. Unmentioned fields pass through subject to the target schema. Construction validates endpoints, adjacency, duplicate edges and paths; the opt-in validation switch additionally checks chain completeness (off by default). Open the configured store with `client.EventStore(ctx, storeName)` and check its error; constructing the client alone does not register schemas with the kernel.

Use **Go field paths**, not JSON keys (`"Location.Aisle"` for a nested field). Compilation resolves each segment through tags and naming policy. Split indices start at zero; combine preserves argument order. Defaults apply to absent properties, not present nulls. Object literals in defaults or value pairs need serialized keys.

`For` declares ordered previous/current pairs and inverts them for downcast; the first match wins, including when multiple previous values have the same inverse key. Unlisted values pass through. To translate in just one direction, use e.g. `b.MapValues("Status", "Status", events.ValueMapping{From: "ok", To: "confirmed"})` in the upcast. A directional operation overrides a shared map on the same target; repeated targets take the last operation. Test missing, null, unknown and ambiguous values rather than assuming the inverse recovers lost information.

For a recipe that needs a prepared dependency, **replace** direct registration with a factory. Supply the actual endpoint descriptors; `factory` here constructs a `*PickRules` exposing the configured `Recipe`. The definition is prepared for the store, not executed per payload:

```go
err = chronicle.RegisterEventMigrationFactory(r, current.Descriptor(), old.Descriptor(), factory,
    func(_ context.Context, rules *PickRules) (events.MigrationDeclaration, error) {
        return events.DefineMigration(current, old, rules.Recipe)
    })
```

## Verify delivery

`events.Decode[StockPicked](store.EventTypes(), appended)` selects the requested shape; `appended.Decode(store.EventTypes())` decodes the exact persisted generation. Check errors and values. Typed reads fall back to raw content when the alternate is absent: to prove backfill, inspect `appended.GenerationalContent[2]` on an old fixture before decoding. Do not mistake a successful decode into zero-valued fields for a successful migration.

Bind reactor/reducer handlers to the desired struct. Choose one generation per ID per observer, including replay handlers; use separate observers for two generations. Compatibility delivery (default) selects alternate content locally if available. To request the subscribed generation as primary content, pass `reactors.WithGenerationDelivery(events.Pinned)` or `reducers.WithGenerationDelivery(events.Pinned)` in the observer options. Pinned dispatch does not select an alternate locally. Verify `Context.EventType.Generation` and business values on both catch-up and live delivery; `Context.AppendedGeneration` tracks the original append (zero means unknown). Observer options do not pin history reads.

## Not supported in this SDK

- Binary-profile or declared enum/flags-profile migration endpoints, even for pass-through: keep the deployed contract; agree on a separate supported evolution path rather than bypassing its codec.
- Collection-element traversal and literal dots inside serialized path segments: map the containing property unchanged if valid; otherwise redesign the contract. Arbitrary Go payload callbacks are not kernel transformations.
- If **any** registered generation for an ID is protected, alternate-generation decoding and historical-generation reactor/reducer declarations are refused. Even a current handler refuses a protected mismatch between its generation and the delivered primary content. Use released primary content of the matching generation; for a current observer request pinned delivery and verify it before cutover. Pinning does not remove registration guards. Never decode ciphertext as a fallback.

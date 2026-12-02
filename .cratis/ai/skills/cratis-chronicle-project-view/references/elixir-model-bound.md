# Declarations on the read model type and fields

The Elixir counterpart of the C# model-bound attributes (`csharp-model-bound.md`). The **type** says which events create, update or remove the read model; each **field** says where its value comes from. They compile to the same definition as the fluent `define/1`, which adds to them: an event mapped in both gets both mappings.

```elixir
defmodule Ledger do
  use Cratis.Chronicle.ReadModels.ReadModel

  from_event OrderPlaced
  from_event PaymentReceived, key: :order_id
  removed_with_event OrderCancelled

  schema do
    field :id, :string, set_from_event_source_id: OrderPlaced
    field :reference, :string, set_from: [{OrderPlaced, set_once: true}, {ReferenceChanged, :new_reference}]
    field :placed_at, :datetime, set_from_context: {OrderPlaced, :occurred}
    field :status, :string, set_value: [{OrderPlaced, "open"}, {OrderCancelled, "cancelled"}]
    field :hold_reason, :string, set_from: {OrderHeld, :reason}, clear_with: OrderReleased
    field :times_held, :integer, count: OrderHeld
    field :charged, :integer, add_from: {AmountCharged, :amount}, subtract_from: {AmountRefunded, :amount}
    field :last_changed, :datetime, from_every: [context: :occurred]
    field :customer_id, :string
    field :customer_name, :string, join: {CustomerRegistered, on: :customer_id, property: :name}
    field :lines, {:list, OrderLine},
      children_from: {LineAdded, key: :line_id, parent_key: :order_id},
      removed_with: {LineRemoved, key: :line_id, parent_key: :order_id}
  end
end
```

## Type

| Declaration | C# | Effect |
|---|---|---|
| `from_event E` | `[FromEvent<E>]` | Create or update from `E`; same-named properties auto-map. |
| `from_event E, key: :prop` / `constant_key: "all"` / `parent_key: :prop` | `key:` / `ConstantKey` / `parentKey:` | Instance key from an event property, one shared instance, or the parent on a child type. |
| `removed_with_event E, key: :prop` | `[RemovedWith<E>]` | Delete the instance. |
| `removed_with_join_event E` | `[RemovedWithJoin<E>]` | On a child type: remove the child from every parent. |
| `variant_of_identity Id, key: :id`, `enters_on_event E` | `[VariantOf<T>]`, `[EntersOn<T>]` | Mutually exclusive stages. |
| `use ReadModel, no_auto_map: true` | `[NoAutoMap]` | Only explicit mappings run. |

## Field

A bare module is "the event property named like the field"; `{Event, :property}` names another; several events are a list; `{Event, set_once: true}` and `{Event, :property, set_once: true}` keep the first value.

| Option | C# | Effect |
|---|---|---|
| `set_from:` | `[SetFrom<E>]`, `SetOnce` | From an event property. |
| `set_value: {E, constant}` | `[SetValue<E>]` | A constant: string, number, boolean, atom, date; `nil` clears. |
| `set_from_context: {E, :occurred}` | `[SetFromContext<E>]` | `:occurred`, `:caused_by` (who caused it; also `:caused_by_subject`, `:caused_by_user_name`), `:sequence_number`, `:correlation_id` or a path such as `"Occurred.Week"`. |
| `set_from_event_source_id: E` | `[SetFromEventSourceId<E>]` | The event source id. |
| `add_from:`, `subtract_from:` | `[AddFrom<E>]`, `[SubtractFrom<E>]` | Numeric event property. |
| `increment:`, `decrement:`, `count:` | `[Increment<E>]`, `[Decrement<E>]`, `[Count<E>]` | Plus one, minus one, per event. |
| `clear_with: E` | `[ClearWith<E>]` | Back to no value. |
| `from_every: [context: :occurred]` or `[property: :version]` | `[FromEvery]` | On every handled event. |
| `join: {E, on: :field, property: :prop}` | `[Join<E>]` | From another event source; `on:` names the field holding that source's id. |
| `children_from: {E, key:, parent_key:}` | `[ChildrenFrom<E>]` | `{:list, Child}` field; also `identified_by:`, `prepend: true`, `order_by:`. |
| `removed_with:`, `removed_with_join:` | `[RemovedWith<E>]`, `[RemovedWithJoin<E>]` | On a collection field: remove a child. |
| `no_auto_map: true`, `not_projected: true` | `[NoAutoMap]`, `[NotProjected]` | Keep out of AutoMap; filled by the query. |

A child type is a `use Cratis.Chronicle.Schema` module with its own `from_event` and field options; the collection is identified by `identified_by:`, else the property named like `key:`, else `:id`.

```elixir
defmodule OrderLine do
  use Cratis.Chronicle.Schema

  from_event LineChanged, key: :line_id, parent_key: :order_id

  schema do
    field :line_id, :string
    field :quantity, :integer, set_from: {LineChanged, :quantity}
    field :changes, :integer, count: LineChanged
  end
end
```

## Rules

- A plain string in a mapping is an expression, never a constant: use `set_value:` or `{:value, "text"}` for text. The kernel accepts letters, digits, spaces and `. _ / : * + -` in a constant.
- A field that is set once or cleared starts as `nil` unless you give a `default:`: the kernel sets a once-field only while it has none, and clears to none.
- A value converts to its field's type: an ISO 8601 event string into a `:datetime`, a constant atom into an `{:enum, ...}`.
- The same property mapped twice from one event fails at compile time; so does a collection without an identity.
- Use `define/1` for what has no declaration, as in C#: dictionary entries keyed by event data, a composite key on the root, keys from event context, a conditional or computed value, a join inside a child that needs a different key.

## In specs

`Cratis.Chronicle.Testing.ReadModelScenario` evaluates these projections in memory, including children, `from_every`, constants, the event context (time and who caused the event) and type conversion; only joins need a real kernel. Prove the parts you depend on against the development kernel (`Integration.setup_isolated_client`, a spec tagged `:integration`): an enum field, `clear_with`, and a constant `""` behave there as they do in memory.

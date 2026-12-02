# Mapping operations (fluent)

Use these calls inside `define/1` of the read model (or of `use Cratis.Chronicle.Projections.Projection, model: Route` in a separate module); `define/1` receives an empty projection and returns it through a pipeline. Declare all target fields in the model's `schema`. A mapping one field can state belongs on the field: see `elixir-model-bound.md`. Matching properties auto-map unless suppressed: `no_auto_map(projection)` (or `use ReadModel, no_auto_map: true`) for explicit mappings only, `no_auto_map(projection, [:driver])` to exclude selected fields.

```elixir
@impl true
def define(projection) do
  projection
  |> from(RouteOpened, set_once: [opened_at: :occurred], set: [state: {:value, "open"}])
  |> from(StopVisited, add: [distance: :km], increment: [completed: 1])
  |> from(VisitReversed, subtract: [distance: :km], decrement: [completed: 1])
  |> from_every(set: [last_subject: {:caused_by, :subject}])
  |> clear_with(DriverReleased, [:driver])
  |> join(DepotRenamed, on: :depot_id, set: [depot_name: :name])
  |> removed_with_join(RouteInvalidated, key: :route_id)
end
```

`from_every` shares mappings across handled inputs; add `include_children: true` to include child inputs. `set_once` writes only when unset. `clear: [:driver]` can accompany other changes. Destination names are schema fields; source atoms map to event property names. The values a mapping takes:

| Value | Meaning |
|---|---|
| `:km` | An event property |
| `:event_source_id`, `:occurred` | The event source id, when the event was recorded |
| `{:caused_by, :subject \| :name \| :user_name}` | The identity that caused the event |
| `{:event_context, :sequence_number}` or `{:event_context, "EventType.Id"}` | A property of the event context (an atom is PascalCase, a string is the path) |
| `{:value, "open"}` | A constant of any type (string, atom for an enum, date, number, boolean; `{:value, nil}` clears) |
| `1`, `true` | A literal number or boolean |
| `"$eventContext(CorrelationId)"` | An explicit kernel expression |

A plain string is an expression, not a constant: `set: [state: "open"]` reads the event property `open`. Use `{:value, "open"}`. Values convert to the field's type (an ISO 8601 event string into a `:datetime`). The join matches the incoming key to the stored depot ID; set `key: :depot_id` when the joining event carries the ID rather than using its own source ID, and name the field that holds the joined source's id with `on:`.

## Dictionaries and keys

```elixir
projection
|> from(StopVisited,
  add: [km_by_zone: {:entry, {:event_content, :zone}, :km}],
  count: [visits_by_driver: {:caused_by, :subject}]
)
|> from(ZoneRetired, remove: [km_by_zone: {:event_content, :zone}])
```

Use `{:map, type}` fields. `set`, `set_once`, `add`, `subtract` take the entry tuple; `count`, `increment`, `decrement`, `remove` take the key source. `{:event_context, :type}` keys by context. Use a stable non-sensitive string key.

For a stored summary, `key: :zone` redirects to the payload; `key: "$value(all)"` makes a singleton. `key: {:composite, [zone: :zone, day: {:event_context, "Occurred.Day"}]}` names ordered components (choose a complete date for a daily key across months). A context key alone also accepts `{:event_context, "Occurred.Year"}`. Keep component names and order identical for every contributing event. Child `parent_key:` accepts the same expressions.

## Children

```elixir
defmodule Manifest do
  use Cratis.Chronicle.ReadModels.ReadModel

  schema do
    field :id, :string
    field :stops, {:list, Stop}
  end

  @impl true
  def define(projection) do
    projection
    |> from(RouteOpened, set: [id: :event_source_id])
    |> children(:stops, [identified_by: :stop_id, order_by: :position], fn stops ->
      stops
      |> from(StopScheduled, key: :stop_id, set: [stop_id: :stop_id, position: :position])
      |> join(StopRenamed, key: :stop_id, set: [name: :name])
      |> removed_with(StopCancelled, key: :stop_id)
    end)
  end
end
```

`Stop` is a `use Cratis.Chronicle.Schema` module with the mapped fields. The child join uses the identified-by property, not a root `on:` path. When the parent is not the event source supply e.g. `parent_key: :route_id`. Nest another `children/4` for grandchildren. For a single input use `children(projection, :stops, from: StopScheduled, identified_by: :stop_id, key: :stop_id, set: [stop_id: :stop_id])`. New items append unless `prepend: true` or `order_by:` is set; use one ordering only. `order_by: [desc: :position]` reverses insertion order by value, not existing items on update. The same collection can be declared on the field with `children_from:` (see `elixir-model-bound.md`).

# Mapping operations

Use these fragments inside the read model (or `use Cratis.Chronicle.Projections.Projection, model: Route` in a separate module). Declare all target fields in the model struct. Matching properties auto-map unless suppressed: declare `no_auto_map` on the model for explicit mappings only, or `no_auto_map [:driver]` to exclude selected fields from automatic copying.

```elixir
from RouteOpened, set_once: [opened_at: :occurred], set: [state: "$value(open)"]
from StopVisited, add: [distance: :km], increment: :completed
from VisitReversed, subtract: [distance: :km], decrement: :completed
from_every set: [last_subject: {:caused_by, :subject}]
clear_with DriverReleased, [:driver]
join DepotRenamed, on: "depot_id", set: [depot_name: :name]
removed_with_join RouteInvalidated, key: :route_id
```

`from_every` shares mappings across handled inputs; add `include_children: true` to include child inputs. `set_once` writes only when unset. `clear: [:driver]` can accompany other changes. Destination names are struct fields; source atoms map to event property names. Numbers and booleans are constants; strings are expressions (use `$value(...)` for literal text). Map context via `:occurred` or e.g. `"$eventContext(CorrelationId)"`; causing identity accepts `:subject`, `:name`, `:user_name`. The join matches the incoming key to the stored depot ID; set `key: :depot_id` when the joining event carries the ID rather than using its own source ID.

## Dictionaries and keys

```elixir
from StopVisited, add: [km_by_zone: {:entry, {:event_content, :zone}, :km}],
                  count: [visits_by_driver: {:caused_by, :subject}]
from ZoneRetired, remove: [km_by_zone: {:event_content, :zone}]
```

Use map fields. `set`, `set_once`, `add`, `subtract` take the entry tuple; `count`, `increment`, `decrement`, `remove` take the key source. `{:event_context, :type}` keys by context. Use a stable non-sensitive string key.

For a stored summary, `key: :zone` redirects to the payload; `key: "$value(all)"` makes a singleton. `key: {:composite, [zone: :zone, day: {:event_context, "Occurred.Day"}]}` names ordered components (choose a complete date for a daily key across months). A context key alone also accepts `{:event_context, "Occurred.Year"}`. Keep component names and order identical for every contributing event. Child `parent_key:` accepts the same expressions.

## Children

```elixir
defmodule Manifest do
  use Cratis.Chronicle.ReadModels.ReadModel, types: [stops: {:list, Stop}]
  defstruct id: "", stops: []
  from RouteOpened, set: [id: :event_source_id]

  children :stops, identified_by: :stop_id, order_by: :position do
    from StopScheduled, key: :stop_id, set: [stop_id: :stop_id, position: :position]
    join StopRenamed, key: :stop_id, set: [name: :name]
    removed_with StopCancelled, key: :stop_id
  end
end
```

Define `Stop` with the mapped fields. The child join uses the identified-by property, not a root `on:` path. When the parent is not the event source supply e.g. `parent_key: :route_id`. Nest another `children` block for grandchildren. For a single input use `children :stops, from: StopScheduled, identified_by: :stop_id, key: :stop_id, set: [stop_id: :stop_id]`. New items append unless `prepend: true` or `order_by:` is set; use one ordering only. `order_by: [desc: :position]` reverses insertion order by value, not existing items on update.

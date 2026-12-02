# Project an Elixir read model

Names are illustrative. With `:cratis_chronicle` in the Mix application, supervise `{Cratis.Chronicle.Client, connection_string: System.fetch_env!("CHRONICLE_URL"), event_store: "Dispatch", otp_app: :dispatch}` against a running kernel. Discovery picks up the app's event types and models; for explicit registration use `event_types: [RouteOpened, StopVisited, RouteClosed]` and `read_models: [Route]` instead of discovery.

Events and read models declare their fields with `schema do ... end` (Chronicle 5; there is no `defstruct` and no `types:`). A read model says where its values come from on the type and its fields, the Elixir counterpart of the C# model-bound attributes, or with the fluent `define/1` pipeline, or with both (`define/1` adds to the declarations).

```elixir
defmodule Route do
  use Cratis.Chronicle.ReadModels.ReadModel

  from_event RouteOpened
  removed_with_event RouteClosed

  schema do
    field :id, :string, set_from_event_source_id: RouteOpened
    field :driver, :string
    field :opened_at, :datetime, set_from_context: {RouteOpened, :occurred}
    field :visits, :integer, count: StopVisited
  end
end
```

The same read model with the fluent pipeline:

```elixir
defmodule Route do
  use Cratis.Chronicle.ReadModels.ReadModel

  schema do
    field :id, :string
    field :driver, :string
    field :opened_at, :datetime
    field :visits, :integer
  end

  @impl true
  def define(projection) do
    projection
    |> from(RouteOpened, set: [id: :event_source_id, opened_at: :occurred])
    |> from(StopVisited, count: :visits)
    |> removed_with(RouteClosed)
  end
end
```

Append registered events on the same route source. After `Cratis.Chronicle.Projections.wait_for(Route, position)` succeeds, `Cratis.Chronicle.read_model(Route, route_id)` returns `{:ok, %Route{}}` after opening and `{:ok, nil}` after closing. Handle `{:error, reason}` separately. Keys default to event source ID; sequence defaults to `"event-log"`. The module's final name segment supplies the ID; specify `id: "RouteStatus"` before renaming. Field defaults seed initial state: a field that is set once or cleared starts as `nil`. `event_sequence: "dispatch-inbox"` selects the one sequence the model reads; same-typed events in other sequences are ignored, so append every event type the model maps with exactly that id as `event_sequence_id:`. `passive: true` folds on demand rather than persisting (keep source-ID keys); `not_rewindable: true` marks the definition non-rewindable, not replay-proof; `no_auto_map: true` turns AutoMap off. For active models the client `default_sink_type_id:` defaults to MongoDB; use `:sql` with a configured SQL sink or `:in_memory` for tests.

- [Declarations on the type and fields](elixir-model-bound.md)
- [Mappings, keys and children (fluent)](elixir-mappings.md)
- [Graph projections and views](elixir-graphs.md)
- [Reading and operating](elixir-reading.md)
- [Purpose-built read models](read-model-design.md)

## Variants

`WorkItem` is an identity module, not a separate registered view. Append the registered events below under one work item source ID. Verify the deployed kernel maps `$eventSourceId` correctly for a full variant transition; client registration alone does not prove it.

```elixir
defmodule WorkItem do
end

defmodule BacklogItem do
  use Cratis.Chronicle.ReadModels.ReadModel

  variant_of_identity WorkItem, key: :id
  enters_on_event IssueCreated
  from_event IssueCreated

  schema do
    field :id, :string, set_from_event_source_id: IssueCreated
    field :title, :string
  end
end

defmodule PullRequestItem do
  use Cratis.Chronicle.ReadModels.ReadModel

  variant_of_identity WorkItem, key: :id
  enters_on_event PullRequestCreated

  schema do
    field :id, :string, set_from_event_source_id: PullRequestCreated
    field :title, :string
    field :pull_request_url, :string, set_from: PullRequestCreated
    field :build_status, :string, set_from: BuildCompleted
  end
end

defmodule WorkItemTitleHandler do
  use Cratis.Chronicle.Projections.GlobalHandler, identity: WorkItem

  @impl true
  def define(projection), do: from(projection, TitleChanged, set: [title: :title])
end
```

`BuildCompleted` is update-only because it isn't an entry event. In ExUnit with a disposable kernel namespace, append it before `PullRequestCreated` and wait for delivery; assert no `PullRequestItem` appears. Append the entry event and a second build with a different status on the same source; assert only the second status is visible on the pull request variant. Use `enters_on_event Event, key: :work_item_id` only when the entrant carries the key in an event field rather than the source ID. The shared title mapping must target a field present on both variants.

A declarative projection keeps only the schema on the read model (`use Cratis.Chronicle.ReadModels.ReadModel`) and moves the mapping to its own module beginning with `use Cratis.Chronicle.Projections.Projection, model: BacklogItem` whose `define/1` returns the pipeline. Do not register both builders for the same model.

## Not supported in this SDK

- No projection tags, pinned projection delivery, custom container, per-projection sink, index declarations or query-only field annotation: use stable IDs, compatibility delivery and client sink settings; manage indexes in the sink and enrich query DTOs outside the projection.
- No typed projection output to an event sequence or stream-scoped passive declaration: use a reactor for intentional event emission or keep a source-keyed passive model. Stream options on a lookup do not declare a projection's stream scope.
- No `from_all`, no `[Nested]` object and no initial-values option: enumerate input types, use a child collection of one item, and give fields a `default:`. No scalar/payload child insertion or polymorphic child discriminator: map identified child fields explicitly or use a reducer.
- No graph collection-expansion macro or typed traversal execution: feed individual relationship events and query through the graph-owning service.
- No public fold event-count result, external batch release helper, materialized-window reactor mode or projection replay command: use the returned position for diagnostics, SDK reads for protected values, observe a page for window updates, and to replay run `cratis chronicle observers replay <observer-id>` (the observer id is the projection id; see `cratis-chronicle-cli-operations`).

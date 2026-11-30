# Go performance checks

## Finite reads

- **Renderer:** obtain controls from `QueryContext.Parameters()`. Filter
  authorized rows, count that selection, then stably order and window at the
  source. Return data and total via `RendererResult`. A plain slice does not
  receive implicit sorting or paging. Use `NewSliceRenderer` with declared
  `SortColumn` entries only for already bounded in-memory data.
- **Explicit page:** return `Page[T]` if the handler did the count and window.
  Arc does not apply a second window. Not supported in this SDK: returning a
  provider-backed queryable for Arc to translate — use a renderer or a page.
- **MongoDB renderer:** return `mongodb.Find[T]` with a trusted filter, through
  a registered renderer for the collection. `RendererOptions.RowFilter` applies
  row authorization before counting. `MaxItems` rejects a requested page size
  larger than the cap or an omitted-page result whose total exceeds it;
  `MaxBSONBytes` caps retained raw BSON and `Timeout` bounds execution. These
  limits fail the query rather than truncate it. Count and window reads are not
  atomic. `Page[T]` from your own handler does not inherit these limits.

## Live queries

`mongodb.Observe` with the renderer for the same binding invalidates the whole
selection on collection change, then rechecks admission and re-runs the
renderer, including count and find. It does not cache authorized membership.
A shared database watch supplies notifications; construction alone is inert.
The provider is a source without a synchronous current value: a plain non-wait
snapshot can be pending, while waiting or streaming executes the initial read.

## Observer delivery

Chronicle enables pages and uses kernel page bounds. Not supported in this SDK:
client-declared page count, byte or delay bounds — tune the kernel instead.
Use `reactors.OnBatch` or `reactors.WithBatchMethod` to combine I/O per page and
`reducers.WithMaxConcurrency` if you must limit concurrent partition folds.

## Projection variants

`VariantOf` groups variants by identity type; `VariantKey` selects the fluent
key property (model-bound variants use the key tag). Use `EntersOn` for entry
and `GlobalFor` for shared property mappings. Peer removal follows event-source
identity even with a redirected entry key. Use `AutoMap` only where it changes
the mapping policy, such as to re-enable a scope that inherits `NoAutoMap`.

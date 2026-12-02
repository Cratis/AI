# Java performance checks

## Finite reads

With the Arc Spring Data integration, declare a static model-bound query with
`Pageable` (or `Sort` if you only need sorting) and pass it through to the
repository. Return its Spring Data `Page<T>` so Arc can normalize the window
and total. Filter in the repository before counting and paging. Do not order
only by a non-unique column or materialize everything before slicing.

For explicit adaptation of `QueryRequest`, `JpaQueryRequestAdapter.toPageable`
and `MongoQueryRequestAdapter.toPageable` are static helpers. A zero size yields
`Pageable.unpaged` with the requested sort; guard omitted paging and oversized
requests on growing data. Not supported in this SDK: returning a provider-backed
queryable for Arc to translate — execute a Spring Data query with `Pageable` and
return the resulting page.

## Live queries

Use the Spring Data observable services' `observePublisher` or callback
methods for live snapshots. Subscribers trigger initial reads and updates
re-run the snapshot query; a transport delta does not reduce these reads. Keep
selections narrow and close callback handles or cancel publisher subscriptions
when done. For shared JPA select-all snapshots, `JpaObservations.observeShared`
shares the observation while subscribers exist; avoid select-all on large sets.

## Observer delivery

Chronicle's Java and Kotlin clients use the same page-capable registration.
Not supported in this SDK: client-declared page count, byte or delay bounds —
review the kernel page limits instead. `@Reducer(maxConcurrency = 1)` applies
when the reducer cannot safely fold separate partitions concurrently.

## Projection variants

Use fluent `variantOf` with the identity class and key property name, and
`entersOn` with the entering event class. Omit `autoMap()` where already active;
preserve `noAutoMap()` where matching fields must not copy.

# Document mappings in Go

In the snippets `p` is the import alias for `github.com/cratis/chronicle.go/projections`. Choose one definition per model. For example, these fields on an order express a related display name, a running amount and an identified collection:

```go
CustomerID string `json:"customerId"`
CustomerName string `json:"customerName" chronicle:"join(CustomerRenamed,on=customerId,from=name)"`
Total int64 `json:"total" chronicle:"add(LineAdded,from=amount)"`
Lines []Line `json:"lines" chronicle:"children(LineAdded,key=lineId,identified-by=id,parent-key=orderId);remove(LineCancelled,key=lineId,parent-key=orderId)"`
```

Use `FromEvent(placed)` to create the order; the join consumes rename events whose source matches `customerId`, not snapshots of customers. Reserve the joined field for that event. `p.RemovedWith(cancelled)` removes the root; `RemovedWithJoin`/`remove-join` is for matching children, not root or nested-object deletion. Explicitly repeat a redirected parent key on removal. A pointer tagged `chronicle:"nested;clear(AddressWithdrawn)"` instead models one optional object. Reachable child tags need no separate model; attach node-level options with `p.WithNodes(p.Node[Line](p.NoAutoMap()))`.

## Fluent writes

For a plain struct build `b := p.NewBuilder("depot-stock", model)` and register the checked result of `b.Build()`. For example, receive quantities into a string-keyed map, leaving other bins unchanged:

```go
bins := p.Path[Stock,map[string]int64]("bins")
p.From(b, received, func(f *p.FromBuilder[Stock,Received]) {
    key := p.KeyFromEvent(p.Path[Received,string]("bin"))
    p.Add(f, p.Entry(bins,key), p.Path[Received,int64]("quantity"))
    p.ContextOnce(f, p.Path[Stock,time.Time]("firstReceipt"), "occurred")
})
p.From(b, retired, func(f *p.FromBuilder[Stock,BinRetired]) {
    p.RemoveKey(f, p.Entry(bins,p.KeyFromEvent(p.Path[BinRetired,string]("bin"))))
})
```

Within a `From` or `Join` callback, `dst` and `src` below stand for typed `p.Path` fields. Choose **one** write per target for that event:

| Expression | Use |
|---|---|
| `p.Map(f,dst,src)` / `p.MapAs(f,dst,src)` | Copy a property; use `MapAs` for different compatible declared types, not a conversion callback. Tag: `set(Received,from=bin)`. |
| `p.Value(f,dst,"open")` / `p.EventSourceID(f,dst)` | Assign a constant / event source. |
| `p.Context(f,dst,"correlationId")` / `p.CausedBy(f,dst,p.CausedBySubject)` | Copy metadata or actor identity (`CausedBySubject`, `CausedByName`, `CausedByUserName`). |
| `p.MapOnce(f,dst,src)` | Set only while unset. `MapAsOnce`, `ValueOnce`, `EventSourceIDOnce`, `ContextOnce`, `CausedByOnce` take their ordinary arguments; tags use `once=true`. Do not seed a first-write target with its final value. |
| `p.Add(f,dst,src)` / `p.Subtract(f,dst,src)` | Adjust by amount. `p.Increment(f,dst)`, `p.Decrement(f,dst)`, `p.Count(f,dst)` adjust by one or count deliveries. |
| `p.Clear(f,dst)` | Write null to a nullable field, not an empty collection. |
| `p.Entry(bins,p.KeyFromContext("subject"))` | Target one dictionary entry instead of a whole field. Use `KeyFromEvent`, scalar `KeyFromContext` or `KeyFromCausedBy(p.CausedByUserName)`. Map, set once, adjust, count or `RemoveKey` there. A `map[uuid.UUID]string` property allows only a whole-property AutoMap or `Map` from the same type on an event, on a materialized MongoDB projection. |
| `p.Join(b,renamed,customerID,func(f *p.FromBuilder[Order,CustomerRenamed]) { p.Map(f,displayName,name) })` | Match another source via model field `customerID`; unmatched join creates nothing. |
| `p.Every(b,func(e *p.EveryBuilder[Order]) { e.IncludeChildren(false); p.EveryContext(e,changed,"occurred") })` | Shared writes on existing subscriptions. `p.All` instead subscribes sequence-wide. `EveryMap(e,dst,"name")`, `EveryCausedBy(e,dst,p.CausedByName)`, `EveryMapOnce`, `EveryContextOnce` are alternatives. Child inclusion defaults true; don't rely on parent timestamps for child-only events. |

## Correlation and structure

- On `From`, `FromEvent`, `Join` or removal pass `p.UsingKey(eventID)` to redirect source identity; `p.UsingKeyFromContext("correlationId")` groups by context; `p.UsingConstantKey("all")` creates a singleton. Child handlers use `p.UsingParentKey(orderID)` or `p.UsingParentKeyFromContext("correlationId")` to select the containing instance.
- For structured identity use `p.UsingCompositeKey(func(k *p.CompositeKeyBuilder[DepotKey,Received]) { p.KeyPart(k,region,regionInEvent); p.KeyPartFromSource(k,depotID) })`. Parts are ordered, named fields of `DepotKey`. `p.KeyPartFromContext(k,subject,"subject")` or `p.KeyPartValue(k,area,"north")` supplies other parts. `UsingCompositeParentKey` takes the same callback for parent identity.
- `p.Children(b,lines,func(c *p.Builder[Line]) { p.From(c,added,nil,p.UsingKey(lineID),p.UsingParentKey(orderID)); c.Configure(p.RemovedWith(cancelled,removeKey,removeParent)) },p.IdentifiedBy(id))` selects an existing item by identity or adds one. `Join` on `c` updates matching children. Normally append; choose **one** of `p.Prepend()`, `p.OrderBy(position)` or `p.OrderByDescending(position)` on `Children`. Keys are identities, not positions. A model-bound `children(...)` on an interface-valued collection needs an unambiguous registered derivative; its discriminator is stamped on creating From writes, not joins.
- `p.Nested(b,address,func(n *p.Builder[Address]) { p.From(n,changed,nil) },p.ClearWith(withdrawn))` maps an optional pointer then removes that object. Avoid joins removing nested objects and children inside nested objects; acceptance of a definition does not establish materialization. A join inside a nested object of a collection child updates every child whose nested join field holds the joined event's key. Older kernels do not run such a join: keep it on the child itself there.
- For mutually exclusive stages register e.g. `p.ModelBound(queued,p.VariantOf[ShipmentStage](),p.EntersOn(booked))` and a dispatched sibling entering on `sent`. Each needs its own key and entry event; entering removes siblings for that identity. Keep entry and removal correlation consistent. For a fluent variant without a key tag pass `p.VariantKey(p.Path[Queued,string]("id"))`. Register the checked result of `p.Global[SharedShipment](p.GlobalFor[ShipmentStage]())` for shared From mappings: target fields must exist on every variant. The global is not another stored view.

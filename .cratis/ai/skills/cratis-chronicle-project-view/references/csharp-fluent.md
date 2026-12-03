# Fluent projection builder in C#

## Contents

- Declare a projection
- Projection scope
- Keys
- Property operations
- Dictionary entries
- Base event types
- Joins
- Children
- Nested objects
- Removal
- Every handled event and all events
- Variants

Use the builder when the read model cannot carry the mapping; the default is model-bound attributes. Events are the ones declared in the model-bound reference.

## Declare a projection

```csharp
using Cratis.Chronicle.Projections;

public record Order(Guid Id, Guid CustomerId, string Reference, string CustomerName, string? Carrier, IEnumerable<OrderLine> Lines);
public record OrderLine(Guid LineId, Guid ProductId, int Quantity, string ProductTitle);

public class OrderProjection : IProjectionFor<Order>
{
    public void Define(IProjectionBuilderFor<Order> builder) => builder
        .From<OrderPlaced>()
        .From<OrderShipped>()
        .Join<CustomerRegistered>(j => j
            .On(m => m.CustomerId)
            .Set(m => m.CustomerName).To(e => e.Name))
        .Children(m => m.Lines, lines => lines
            .IdentifiedBy(l => l.LineId)
            .From<LineAdded>(f => f.UsingParentKey(e => e.OrderId).UsingKey(e => e.LineId))
            .RemovedWith<LineRemoved>(r => r.UsingParentKey(e => e.OrderId).UsingKey(e => e.LineId)))
        .RemovedWith<OrderCancelled>();
}
```

The class is discovered; nothing is registered by hand. `From<TEvent>()` without a callback AutoMaps same-named properties and keys the instance by event source id.

## Projection scope

Methods on `IProjectionBuilderFor<T>` (root only):

| Method | Effect |
|---|---|
| `FromEventSequence(id)` | Read another event sequence than the event log. |
| `ContainerName(name)` | Store under this collection or table name instead of the naming-policy default. Every projection of the read model must use the same name. Arc's injected `IMongoCollection<T>` and `IMongoDatabase.GetCollection<T>()` still resolve the naming-policy default: get the collection by the explicit name (`database.GetCollection<T>("name")`) or read through `IReadModels`. |
| `Passive()` | Compute on read; store nothing. Only the stream whose event source id is the requested key is read, so never combine it with `UsingKey` or events from other sources. |
| `NotRewindable()` | Marks the definition non-rewindable; does not block observer replay. |
| `VariantOf<TIdentity>(m => m.Id)`, `EntersOn<TEvent>()` | Declare a variant; see [Variants](#variants). |

Methods available at root, in `Children` and in `Nested`:

| Method | Effect |
|---|---|
| `From<TEvent>(...)` | Create or update from an event. `TEvent` can be a base type or interface; see [base event types](#base-event-types). |
| `Join<TEvent>(...)` | Enrich from an event of another source. |
| `FromEvery(...)`, `FromAll(...)` | Map on every handled event, or on all events in the sequence. |
| `RemovedWith<TEvent>(...)` | Remove the instance or child. |
| `RemovedWithJoin<TEvent>(...)` | Child scope only: remove the matching child from every parent. At root it removes nothing; see [Removal](#removal). |
| `Children(m => m.Items, ...)`, `Nested(m => m.Part, ...)` | Child collection, single optional object. |
| `NoAutoMap()`, `AutoMap()` | Turn AutoMap off for this scope and below, or back on in a nested scope. |
| `WithInitialValues(() => new T(...))` | Starting state for a new instance; the callback runs once when the definition is built and event mappings apply on top. A `Children` collection in it is dropped from the root write. |

## Keys

Inside `From`, `Join` and `RemovedWith` callbacks:

| Method | Key |
|---|---|
| none | event source id |
| `UsingKey(e => e.Prop)` | an event property |
| `UsingKeyFromContext(c => c.Prop)` | an event-context value |
| `UsingConstantKey("summary")` | one shared instance for all events |
| `UsingCompositeKey<TKey>(k => k.Set(x => x.A).To(e => e.A).Set(x => x.B).ToEventContextProperty(c => c.Occurred))` | several values forming a key object |
| `UsingParentKey(e => e.Prop)`, `UsingParentKeyFromContext(...)`, `UsingParentCompositeKey<TKey>(...)`, `UsingConstantParentKey("...")` | in a child scope, the parent instance the event belongs to |

```csharp
public record PaymentKey(Guid OrderId, DateTimeOffset Received);
public record Payment(PaymentKey Id, decimal Amount);

public class PaymentProjection : IProjectionFor<Payment>
{
    public void Define(IProjectionBuilderFor<Payment> builder) => builder
        .From<PaymentReceived>(f => f
            .UsingCompositeKey<PaymentKey>(k => k
                .Set(x => x.OrderId).To(e => e.OrderId)
                .Set(x => x.Received).ToEventContextProperty(c => c.Occurred)));
}
```

Use the same key structure for every event that targets the same instance.

For a weekly bucket take the ISO date parts from the context: `ToEventContextProperty(c => c.Occurred.WeekYear())` and `ToEventContextProperty(c => c.Occurred.Week())` (extension methods from `using Cratis.Chronicle.Properties;`). Always pair `Week()` with `WeekYear()`, never with the calendar `Occurred.Year`: around New Year a date can belong to week 1 of the next week-year or week 52/53 of the previous one. Do not add computed week fields to events.

## Property operations

| Call | Effect |
|---|---|
| `Set(m => m.P).To(e => e.Q)` | Set from an event property. |
| `Set(m => m.P).ToValue(value)` | Set a constant. |
| `Set(m => m.P).ToEventSourceId()` | Set from the event source id. |
| `Set(m => m.P).ToEventContextProperty(c => c.Occurred)` | Set from event context, including `c.CausedBy.Subject`. |
| `SetOnce(m => m.P).To(...)` and the other `To...` forms | First value wins; a cleared value can be set again. |
| `Clear(m => m.P)` | Set a nullable member to null. |
| `Add(m => m.P).With(e => e.Q)`, `Subtract(m => m.P).With(e => e.Q)` | Add or subtract an event value. |
| `Increment(m => m.P)`, `Decrement(m => m.P)`, `Count(m => m.P)` | Plus one, minus one, count events. |
| `SetThisValue().To(e => e.Q)` | In a child scope of primitive values, the child itself is the value. |

```csharp
.From<OrderPlaced>(f => f
    .SetOnce(m => m.PlacedBy).ToEventContextProperty(c => c.CausedBy.Subject)
    .Set(m => m.Status).ToValue("open")
    .Add(m => m.Total).With(e => e.Deposit))
.From<OrderReleased>(f => f.Clear(m => m.HoldReason))
```

## Dictionary entries

A read-model member of type `IDictionary<string, TValue>` holds one entry per key resolved from each event. Every operation has an overload taking the dictionary and a key selector over the event, or over the event context.

```csharp
public record ProductSales(Guid Id, IDictionary<string, long> UnitsByProduct, IDictionary<string, int> LinesByUser);

public class ProductSalesProjection : IProjectionFor<ProductSales>
{
    public void Define(IProjectionBuilderFor<ProductSales> builder) => builder
        .From<LineAdded>(f => f
            .UsingKey(e => e.OrderId)
            .Add(m => m.UnitsByProduct, e => e.ProductId).With(e => e.Quantity)
            .Count(m => m.LinesByUser, c => c.CausedBy.Subject))
        .From<LineRemoved>(f => f
            .UsingKey(e => e.OrderId)
            .RemoveKey(m => m.LinesByUser, c => c.CausedBy.Subject));
}
```

- Overloads: `Set`, `SetOnce`, `Add`, `Subtract`, `Increment`, `Decrement`, `Count`, `RemoveKey`.
- Keys are strings. A key from event content must not be empty, contain `.`, `[`, `]` or a null character, or start with `$`; such an event fails on its partition. A missing or null key skips the mapping for that event.
- A key from event context or the causing identity is not checked, and a `.` in it nests the value. Key by `CausedBy.Subject`, not by a user name or email.
- An event property the event type does not have fails at registration.

## Base event types

`From<TBase>()` accepts a base type or an interface and registers every known event type assignable to it, each with the same mappings, key and parent key. It works at the root, in `Children` and in `Nested`.

- Add `From<TConcrete>()` for an exception. The two are combined: the concrete registration wins on conflicting properties and supplies the key and parent key, whatever the call order.
- Event types not assignable to `TBase` are not included; mapping every event type in the sequence is `FromAll`.

## Joins

```csharp
.Join<CustomerRegistered>(j => j
    .On(m => m.CustomerId)
    .Set(m => m.CustomerName).To(e => e.Name)
    .Set(m => m.CustomerSince).ToEventContextProperty(c => c.Occurred))
```

A join maps the joined event's payload and, with `ToEventContextProperty`, its context, such as when the joined fact occurred.

`On` names the read-model member holding the match value; live joins match the joined event’s source ID by default, or its explicit `UsingKey` value; a root join falls back to the source ID when that value is null. `On` does not rename anything: map each differently named property with `Set`. A join-only event updates existing instances and never creates a root; an independent keyed `From` for the same event can create one. In a child scope, `children.Join<TEvent>()` joins on the child’s `IdentifiedBy` member and takes the same property operations; it has no `On`. Call `IdentifiedBy` before `Join`; otherwise building the projection throws `MissingIdentifiedByPropertyExpressionWhenJoiningWithEvent` at startup.

Root backfill looks up earlier joined events by source ID, not by `UsingKey`. Use source IDs for joins that must work in either event order. If the explicit key differs, create the root with its match value before appending the joined event. Backfill runs after local mappings and can overwrite them, so give each field one owner.

## Children

```csharp
.Children(m => m.Lines, lines => lines
    .IdentifiedBy(l => l.LineId)
    .OrderByDescending(l => l.Quantity)
    .From<LineAdded>(f => f.UsingParentKey(e => e.OrderId).UsingKey(e => e.LineId))
    .Join<ProductListed>(j => j.On(l => l.ProductId).Set(l => l.ProductTitle).To(e => e.Title))
    .RemovedWith<LineRemoved>(r => r.UsingParentKey(e => e.OrderId).UsingKey(e => e.LineId)))
```

| Method | Effect |
|---|---|
| `IdentifiedBy(c => c.Id)` | The child member that holds the identity. |
| `Prepend()` | New children first. |
| `OrderBy(c => c.P)`, `OrderByDescending(c => c.P)` | Keep sorted as children are added; one ordering per collection. |
| `FromEventProperty<TEvent>(e => e.Item)` | The child is a value already on the event. |
| everything in the shared scope table | `From`, `Join`, `RemovedWith`, `RemovedWithJoin`, nested `Children`, `Nested`, `FromEvery`. |

Without `UsingParentKey` the event source id selects the parent. Two child operations exist inside a root `From` callback:

- `AddChild(m => m.Tags, e => e.Tag)` appends an event property to a collection of primitive values; no identity is needed and repeated values are added again.
- `AddChild<TChild>(m => m.Items, c => c.IdentifiedBy(i => i.Id).UsingKey(e => e.ItemId).FromObject(e => e.Item))` adds an object carried on the event as an identified child.

## Nested objects

```csharp
.Nested(m => m.Hold, hold => hold
    .From<OrderHeld>()
    .ClearWith<OrderReleased>())
```

`Nested` projects one optional object on a nullable member. `From` creates or updates it; `ClearWith<TEvent>()` sets the member back to null and can be repeated. Inside a child scope, give the nested `From` the child's key with `UsingKey`.

## Removal

| Call | Effect |
|---|---|
| `RemovedWith<TEvent>()` | Remove the instance (root) or child whose key is the event source id. |
| `RemovedWith<TEvent>(r => r.UsingKey(e => e.Id))` | Key from the event; also `UsingKeyFromContext`, `UsingCompositeKey`, `UsingConstantKey` and the parent-key methods. |
| `RemovedWithJoin<TEvent>()` in a child scope | Remove the matching child from every parent, for an event of the child's own source. Accepts the key methods. |

`RemovedWithJoin` at root removes nothing: the client logs a warning and leaves it out of the definition it sends. To remove a root on an event of another source, use `RemovedWith<TEvent>` with `UsingKey` on the event property that holds the root's key.

## Every handled event and all events

```csharp
.FromEvery(e => e
    .Set(m => m.LastChanged).ToEventContextProperty(c => c.Occurred)
    .ExcludeChildProjections())
```

| Scope | Operations |
|---|---|
| `FromEvery(...)`: every event type the projection already handles, including child events | `Set(...)` and `SetOnce(...)` with `ToValue`, `ToEventSourceId`, `ToEventContextProperty`; `ExcludeChildProjections()` keeps child events from triggering it. |
| `FromAll(...)`: every event type in the sequence, creating instances keyed by event source id by default. Combines with `From<T>`: that event applies these mappings once, with its configured key. Child-only events apply to the parent, using the child's parent key; there is no `ExcludeChildProjections()` | `Set`, `SetOnce`, `Count`, `Increment`, `Decrement`, each of the counters also with a dictionary and an event-context key selector, such as `Count(m => m.ByType, c => c.EventType.Id)`. |

## Variants

```csharp
public class OpenOrderProjection : IProjectionFor<OpenOrder>
{
    public void Define(IProjectionBuilderFor<OpenOrder> builder) => builder
        .VariantOf<OrderStage>(m => m.Id)
        .EntersOn<OrderPlaced>();
}
```

One projection per variant, all naming the same identity type. The entering event creates the variant and removes the entity from the other variants of the group; other mapped events are update-only.

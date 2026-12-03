# Model-bound projection attributes in C#

## Contents

- Events used below
- Event sources and keys
- Property mappings
- Every handled event and all events
- Joins
- Children
- Nested objects and clearing
- Removal
- Variants
- AutoMap control
- Not supported as attributes

Attributes live in `Cratis.Chronicle.Projections.ModelBound`, except `[NoAutoMap]` in `Cratis.Chronicle.Projections` and `[Key]` in `Cratis.Chronicle.Keys`. They go on the read-model type, its properties or its record parameters. `[FromAll]` targets properties only: on a record parameter write `[property: FromAll]`.

## Events used below

```csharp
[EventType] public record OrderPlaced(Guid CustomerId, string Reference, decimal Deposit);
[EventType] public record OrderShipped(string Carrier);
[EventType] public record OrderHeld(string Reason);
[EventType] public record OrderReleased;
[EventType] public record OrderCancelled;
[EventType] public record PaymentReceived(Guid OrderId, decimal Amount);
[EventType] public record AmountCharged(decimal Amount);
[EventType] public record AmountRefunded(decimal Amount);
[EventType] public record ReferenceChanged(string Reference);
[EventType] public record LineAdded(Guid OrderId, Guid LineId, Guid ProductId, int Quantity);
[EventType] public record LineRemoved(Guid OrderId, Guid LineId);
[EventType] public record CustomerRegistered(string Name);
[EventType] public record ProductListed(string Title);
[EventType] public record ProductDelisted;
```

## Event sources and keys

| Attribute | Use |
|---|---|
| `[FromEvent<TEvent>]` on the type | Create or update the instance from `TEvent`, AutoMapping same-named properties. Repeat per event type. |
| `[FromEvent<TEvent>(key: nameof(TEvent.Prop))]` | The instance key is an event property, not the event source id. |
| `[FromEvent<TEvent>(ConstantKey = "summary")]` | Every `TEvent` lands on one shared instance. |
| `[FromEvent<TEvent>(parentKey: nameof(TEvent.Prop))]` on a child type | Route an update event to the child under the parent that property names. |
| `[Key]` on a member | The member that holds the instance key (or the child identity on a child type). |

A property-level mapping attribute (`SetFrom`, `AddFrom`, `Count`, `Join`, ...) subscribes to its event by itself; `[FromEvent<T>]` is needed only for AutoMap or a non-default key.

```csharp
[FromEvent<PaymentReceived>(key: nameof(PaymentReceived.OrderId))]
public record OrderPayment([Key] Guid Id, decimal Amount);
```

## Property mappings

| Attribute | What it does |
|---|---|
| `[SetFrom<TEvent>]` | Set from the event property with the same name. Pass `nameof(TEvent.Other)` when the names differ. |
| `[SetFrom<TEvent>(SetOnce = true)]` | First value wins; later events leave it. A cleared (null) value can be set again. |
| `[SetValue<TEvent>(value)]` | Set a constant when `TEvent` occurs. `null` clears. |
| `[SetFromContext<TEvent>(nameof(EventContext.Occurred))]` | Set from event context (occurred, sequence number, correlation id, caused-by). Without an argument it uses the context property named like the member. The path can end in an ISO date part: `"Occurred.WeekYear"`, `"Occurred.Week"`. Also takes `SetOnce`. |
| `[SetFromEventSourceId<TEvent>]` | Set from the event source id. Also takes `SetOnce`. |
| `[AddFrom<TEvent>]`, `[SubtractFrom<TEvent>]` | Add or subtract the numeric event property with the same name, or the named one. |
| `[Increment<TEvent>]`, `[Decrement<TEvent>]` | Plus or minus one per event. |
| `[Count<TEvent>]` | Plus one per event; use for "how many happened". |
| `ConstantKey = "..."` on `Count`, `Increment`, `Decrement` | Count onto one shared instance across event sources. |
| `[ClearWith<TEvent>]` on a nullable member | Set the member to null when `TEvent` occurs. |

```csharp
public record OrderLedger(
    [Key] Guid Id,
    [SetFrom<OrderPlaced>(SetOnce = true)] string Reference,
    [SetFromContext<OrderPlaced>(nameof(EventContext.Occurred))] DateTimeOffset PlacedAt,
    [SetValue<OrderPlaced>("open")]
    [SetValue<OrderCancelled>("cancelled")] string Status,
    [SetFrom<OrderHeld>(nameof(OrderHeld.Reason))]
    [ClearWith<OrderReleased>] string? HoldReason,
    [Count<OrderHeld>] int TimesHeld);

public record OrderBalance(
    [Key] Guid Id,
    [AddFrom<AmountCharged>(nameof(AmountCharged.Amount))]
    [SubtractFrom<AmountRefunded>(nameof(AmountRefunded.Amount))] decimal Charged);
```

A scalar clear (`[ClearWith]` or `[SetValue<TEvent>(null)]` on an ordinary member) needs a nullable member: `string?`, `DateTimeOffset?`. A `[ClearWith]` on a `[Nested]` member is different: it clears the whole nested object and is not subject to this check. On a non-nullable member with a scalar clear the analyzer reports CHR0048, and building the projection throws `CannotClearNonNullableMember` at startup even when CHR0048 is suppressed. A reference type compiled with nullable analysis disabled is not checked, so `#nullable disable` hides the problem for `string`; a value type that is not `Nullable<T>` (`DateTimeOffset`) always fails. Make the member nullable; do not use a placeholder such as `""` for "no value".

## Every handled event and all events

| Attribute on a member | Scope |
|---|---|
| `[FromEvery(contextProperty: nameof(EventContext.Occurred))]` | Set from event context on every event type this projection already handles. Does not widen the subscription. |
| `[FromEvery(property: "Version")]` or `[FromEvery]` | Set from an event property every handled event carries; without arguments the property is named like the member. |
| `[FromAll]`, `[FromAll(contextProperty: ...)]`, `[FromAll(property: ...)]` | Same sources, but subscribes the projection to every event type in the sequence, creating instances keyed by event source id. |

```csharp
[FromEvent<OrderPlaced>]
[FromEvent<OrderShipped>]
public record OrderAudit(
    [Key] Guid Id,
    string Reference,
    [FromEvery(contextProperty: nameof(EventContext.Occurred))] DateTimeOffset LastChanged);
```

Only one every-event mapping can target a member. `[FromAll]` on a child or nested type maps into that object and does not widen the root subscription.

## Joins

`[Join<TEvent>(on, eventPropertyName)]` on a member copies a value from an event of another event source. `on` names the read-model member that holds the other source's id; the joined event is matched by its event source id. `eventPropertyName` defaults to the member's name.

```csharp
[FromEvent<OrderPlaced>]
public record OrderWithCustomer(
    [Key] Guid Id,
    Guid CustomerId,
    [Join<CustomerRegistered>(on: nameof(CustomerId), eventPropertyName: nameof(CustomerRegistered.Name))]
    string CustomerName);
```

- A join never creates an instance; it fills instances that exist and resolves stored joined events when the instance is created later.
- Without `on` at the root the annotated member itself is the join key; inside a child the child's identity is.
- Repeat `[Join<>]` per member and per event type; a later joined event of the same type updates every matching instance.

## Children

For a polymorphic collection such as `IEnumerable<ILine>`, mark the sole concrete implementation `[Cratis.Serialization.DerivedType("parcel", typeof(ILine))]`. Chronicle discovers its key and mappings and writes its discriminator. With zero or multiple implementations it retains the declared item type; use a concrete collection when the projection needs implementation-specific mappings.

`[ChildrenFrom<TEvent>(key, identifiedBy, parentKey)]` on a collection member adds or updates an item.

| Parameter | Meaning | Default |
|---|---|---|
| `key` | Event property that identifies the child | event source id |
| `identifiedBy` | Child member that holds the identity | the child's `[Key]` member, then `Id`, then a member named like `key` |
| `parentKey` | Event property that selects the parent instance | the first event property whose type matches the parent's `Id` type (excluding the child key), else the event source id |
| `CompositeKey = new[] { ... }` | Several event properties form the child identity, mapped to the same paths in the child's key object | none |
| `Prepend = true` | Insert new children first | append |
| `OrderBy = nameof(Child.P)` / `OrderByDescending` | Keep the collection sorted as children are added | append |

```csharp
[FromEvent<OrderPlaced>]
public record OrderWithLines(
    [Key] Guid Id,
    string Reference,
    [ChildrenFrom<LineAdded>(key: nameof(LineAdded.LineId), parentKey: nameof(LineAdded.OrderId))]
    [RemovedWith<LineRemoved>(key: nameof(LineRemoved.LineId), parentKey: nameof(LineRemoved.OrderId))]
    IEnumerable<OrderLine> Lines);

public record OrderLine(
    [Key] Guid LineId,
    Guid ProductId,
    int Quantity,
    [Join<ProductListed>(on: nameof(ProductId), eventPropertyName: nameof(ProductListed.Title))] string ProductTitle);
```

- State `parentKey` whenever the event carries more than one property of the parent's id type, or the parent id member is not named `Id`.
- Attributes on the child type are processed too: property mappings, counters, joins, and a class-level `[FromEvent<TEvent>(parentKey: ...)]` for events that update an existing child by AutoMap.
- One ordering per collection. Ordering places new children only; updating a child never moves it. Equal sort values fall back to the child identity, ascending.
- Use the same `CompositeKey` paths in the same order on every declaration for the collection, including `[RemovedWith]`.

## Nested objects and clearing

`[Nested]` on a nullable member projects one optional object. The nested type carries its own `[FromEvent<>]` (create or update) and `[ClearWith<>]` (set the parent member back to null).

```csharp
[FromEvent<OrderPlaced>]
public record OrderWithHold([Key] Guid Id, string Reference, [Nested] Hold? Hold);

[FromEvent<OrderHeld>]
[ClearWith<OrderReleased>]
public record Hold(string Reason);
```

Repeat `[ClearWith<>]` for several clearing events. Use a child collection instead when the parent holds several independently identified items.

## Removal

| Attribute | Where | Effect |
|---|---|---|
| `[RemovedWith<TEvent>]` | read-model type | Delete the instance whose key is the event source id. |
| `[RemovedWith<TEvent>(key: nameof(TEvent.Prop))]` | read-model type | Delete the instance the event property names. |
| `[RemovedWith<TEvent>(key, parentKey)]` | collection member or child type | Remove one child; the parent stays. `parentKey` defaults to the event source id here. |
| `[RemovedWith<TEvent>(CompositeKey = ...)]` | collection member | Remove a child with a composite identity. |
| `[RemovedWithJoin<TEvent>(key)]` | collection member or child type | Remove the matching child from every parent that holds it, for an event of the child's own source. `key` defaults to the event source id. |
| `[RemovedWith<TEvent>(detach: true)]` | graph node | Delete the node together with its edges. |

```csharp
public record Catalogue(
    [Key] Guid Id,
    [ChildrenFrom<LineAdded>(key: nameof(LineAdded.ProductId), parentKey: nameof(LineAdded.OrderId))]
    [RemovedWithJoin<ProductDelisted>]
    IEnumerable<CatalogueEntry> Entries);

public record CatalogueEntry([Key] Guid ProductId, int Quantity);
```

Repeat `[RemovedWith<>]` when several events end the lifetime. `[RemovedWithJoin]` works on a collection member or child type; on the root read-model type it removes nothing and the client and kernel log a warning. To remove a root on an event of another source, use `[RemovedWith<TEvent>(key: nameof(TEvent.Prop))]` with the property that holds the root's key.

## Variants

Variants are separate read models for mutually exclusive stages of one identity. Entering one variant removes the entity from the others in the group.

```csharp
public class OrderStage;

[VariantOf<OrderStage>]
[EntersOn<OrderPlaced>]
public record OpenOrder([property: Key] Guid Id, string Reference);

[VariantOf<OrderStage>]
[EntersOn<OrderShipped>]
public record ShippedOrder([property: Key] Guid Id, string Reference, string Carrier);

[GlobalFor<OrderStage>]
public record OrderStageShared([property: SetFrom<ReferenceChanged>] string Reference);
```

- `[VariantOf<TIdentity>]` groups the variants; the identity type is only a marker. Every variant needs a key and an `[EntersOn<TEvent>]`; `[EntersOn<TEvent>(key: ...)]` when the key is an event property.
- Only the entering event creates a variant. Every other mapped event is update-only and cannot recreate an instance that moved on.
- Map an updating event with the usual `[SetFrom<TEvent>]` or `[FromEvent<TEvent>]`. It becomes a join on the variant key that is also resolved from stored history when the entering event creates the variant, so an update appended earlier still fills its member.
- An explicit `[Join<TEvent>]` on a non-entering event keeps the event source id as key and its own `On` (the member's name unless `on:` is set); write `on: nameof(Id)` to match the variant key. Its mappings win over conflicting `From` mappings.
- `[GlobalFor<TIdentity>]` declares mappings shared by all variants; every variant must have the mapped member.

## AutoMap control

- `[NoAutoMap]` on a type turns AutoMap off for it; only explicit mappings run. It also works on a child or nested type.
- `[NoAutoMap]` on one member keeps that member out of AutoMap.
- `[NotProjected]` on a member states that the query serving the model fills it; AutoMap skips it and the analyzer does not report it as unmapped.

## Not supported as attributes

Use the fluent builder for: dictionary entries keyed by event data, a composite key on the root instance, keys taken from event context on `FromEvent`, a child taken from an object on the event (`FromEventProperty`, `AddChild`), initial values, a container name, and excluding children from an every-event mapping.

- `[Join<TEvent>]` on a member takes a payload property of the joined event, and `[SetFromContext<TEvent>]` maps the context of a local event, not of a joined one. For the joined event's context, such as when it occurred, use a fluent join.
- Attributes bind to the type, not to each use of it. One type used for two members (a billing and a shipping address) cannot map differently per member: use separate fluent `Nested` scopes.

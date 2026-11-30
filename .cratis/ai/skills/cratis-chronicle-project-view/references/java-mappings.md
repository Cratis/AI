# Java document mapping builders

Use a single `IProjectionFor<Bin>` instead of class-level event mappings when names, keys or operations need explicit control. Pass Java class literals, property-name strings and void block lambdas. These are declaration builders, not callbacks that run per event. Supply the corresponding fields on the model and payloads.

```java
class BinProjection implements IProjectionFor<Bin> {
    public void define(IProjectionBuilderFor<Bin> b) {
        b.from(BinOpened.class, f -> {
            f.usingKey("binId");
            f.set("zoneCode").toProperty("zone");
            f.setOnce("openedBy").toCausedBy(CausedByProperty.SUBJECT);
        }).join(ZoneNamed.class, j -> {
            j.on("zoneCode");
            j.set("zoneName").toProperty("name");
        }).from(StockReceived.class, f -> {
            f.usingKey("binId");
            f.add("units").with("quantity");
            f.increment("deliveries");
            f.add("bySku", DictionaryKey.fromEvent("sku")).with("quantity");
        }).removedWith(BinClosed.class);
    }
}
```

The join matches the zone event's key against stored `zoneCode`; it cannot create bins. Here close events use the bin's source id. For removal by another payload id use `removedWith(E.class, k -> { k.usingKey("binId"); })`; `removedWithJoin` removes via a join instead. `notRewindable()`, `noAutoMap()` and `autoMap()` configure the definition.

| Need | Inside the corresponding builder |
|---|---|
| Group keys | `f.usingConstantKey("warehouse")` folds into one row; alternatively `f.usingCompositeKey(k -> { k.property("sku", "sku"); k.toEventContextProperty("source", "eventSourceId"); })` names each component and its input. |
| Set or clear | `f.set("mode").toValue("open")`; `toValue(null)` clears a nullable field. `toProperty("address.city")` reads a path; `setOnce` keeps the first value. |
| Metadata | `f.set("lastSeen").toEventContextProperty("occurred")`; `toCausedBy` accepts `SUBJECT`, `NAME` or `USER_NAME`. `toEventSourceId()` declares a source-id mapping; for a required populated identity, carry and map the payload id and verify stored values. |
| Numeric updates | `f.subtract("units").with("quantity")` reverses an amount; `count("receipts")`, `increment("units")`, `decrement("remaining")` change by one. |
| Dictionary entry | Add a `DictionaryKey` argument to `set`, `setOnce`, `add`, `subtract`, `increment`, `decrement` or `count`; `f.removeKey("bySku", DictionaryKey.fromEvent("sku"))` deletes only that entry. Alternative keys: `DictionaryKey.fromContext("eventType.id")`, `DictionaryKey.fromCausedBy(CausedByProperty.SUBJECT)`. |
| Shared mapping | `b.fromEvery(a -> { a.set("lastSeen").toEventContextProperty("occurred"); a.count("byType", "eventType.id"); })`; `fromAll` is the same mapping, including children. Supports `setOnce`, constants, payload/source/context/causing identity and context-keyed increment/decrement. |
| Variant | `b.variantOf(BinIdentity.class, "binId").entersOn(BinOpened.class)`; populate `binId` in the entering mapping. |

```java
b.children("slots", Slot.class, c -> {
    c.identifiedBy("sku");
    c.orderByDescending("priority");
    c.from(SlotAssigned.class, f -> {
        f.usingParentKey("binId");
        f.usingKey("sku");
        f.set("sku").toProperty("sku");
        f.set("priority").toProperty("priority");
    });
}).nested("inspection", Inspection.class, n -> {
    n.from(BinInspected.class, f -> { f.set("result").toProperty("result"); });
    n.clearWith(InspectionExpired.class);
});
```

`identifiedBy` names the child field; `usingKey` and `usingParentKey` name event properties. Default placement appends; choose **one** of `prepend()`, `orderBy("priority")`, `orderByDescending("priority")`. A nested member is one object, not a keyed collection. The Java children builder has no child join or child removal callback: use a Kotlin property-annotated model in a mixed JVM project, or a reducer if the update cannot be declared reliably from Java.

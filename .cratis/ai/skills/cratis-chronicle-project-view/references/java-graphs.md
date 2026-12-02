# Graph declarations and views from Java

Use `io.cratis.chronicle.projections.graphs`, the ordinary projection event annotations, and `io.cratis.chronicle.keys.Key`. Discover the whole graph together; do not also mark its elements as document read models.

```java
@Graph("Routing") @Node @FromEvent(eventType = DepotOpened.class)
@RemovedWith(eventType = DepotClosed.class, detach = true)
record Depot(@Key String depotId, String city) {}

@Graph("Routing") @Edge("CONNECTS")
@EdgeFrom(eventType = LaneOpened.class, sourceKey = "origin", targetKey = "destination", identity = "laneId")
@EdgeRemovedWith(eventType = LaneClosed.class, sourceKey = "origin", targetKey = "destination", identity = "laneId")
record Lane(@EdgeSource(Depot.class) String origin, @EdgeTarget(Depot.class) String destination,
            String capacity) {}
```

Use exactly one node key and one edge source and target. An endpoint selector defaults to event source id; `identity` distinguishes parallel edges with the same endpoints. Supply matching selectors on removal. Detach removes incident edges when deleting a node.

For a separate definition annotate an `IGraphProjection` implementation with `@Graph("Routing")`. In `define(IGraphProjectionBuilder b)`:

```java
b.node(Depot.class, n -> {
    n.identifiedBy("depotId").from(DepotOpened.class)
        .from(DepotRenamed.class, f -> { f.usingKey("depotId").onlyWhenExisting(); });
}).edge(Lane.class, Depot.class, Depot.class, e -> {
    e.named("CONNECTS").from(LaneOpened.class, f -> {
        f.usingSourceKey("origin").usingTargetKey("destination").usingIdentity("laneId");
        f.set("capacity").toProperty("capacity");
    });
});
```

Use plain fluent element types rather than simultaneously registering annotated declarations. Graph `set` supports `toValue`, `toProperty`, `toEventSourceId` and `toEventContextProperty`. For numeric fields use `add("load", "quantity")`, `subtract("load", "quantity")`, `increment("visits")`, `decrement("remaining")` or `count("openings")`. Graph mappings do not offer a collection-expansion builder: represent one relationship per event.

```java
@ViewOf(Depot.class)
record Arrival(@Key String depotId, String city, @FromEdge String capacity) {}

@ViewOf(Depot.class)
record Departures(@Key String depotId,
    @Follows(value = Lane.class, direction = FollowDirection.Outgoing) List<Arrival> destinations) {}
```

A view projects node properties and traverses to another view. A list requests many; a single member requests one. Use `@FromEdge(source = "capacity")` for a renamed incoming-edge field. `@ViewOf(name = "…", value = Depot.class)` overrides the view name. Direction is derived for unambiguous labels; specify `Incoming` or `Outgoing` for a self-edge. Keep the shape acyclic. Include views in discovery for validation; this is not a query. Use Neo4j/Cypher to verify creation and removal after replay. `withDefaultGraphSinkTypeId(WellKnownSinkTypes.IN_MEMORY_GRAPH)` selects a disposable graph sink instead of Neo4j, not an in-process traversal API.

Declaration errors are thrown at registration: `NodeMustHaveExactlyOneKey`, `EdgeMustHaveOneSourceAndOneTarget`, `EdgeCanHaveOnlyOneIdentifyingKey`, `NestedObjectInGraph` (properties must be primitives or collections of primitives), `GraphElementCannotBeReadModel` (a node or edge also marked as a read model) and `UnknownGraphEventProperty`. A view that breaks a rule throws a subtype of `InvalidGraphView`; `getReason()` names the rule and `getView()` the class.

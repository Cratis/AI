# Declare a graph and its views in Go

Use `github.com/cratis/chronicle.go/graphs`. Define separate node/edge structs, not registered document models. Give each node one `chronicle:"key"` field (or select the property with `IdentifiedBy("id")`). Use scalar properties; model a related object as another node, not an embedded object.

```go
person := graphs.NewNode[Person]().From(registered, graphs.UsingKey("personId")).
    RemovedWith(departed, graphs.UsingKey("personId"), graphs.Detach())
team := graphs.NewNode[Team]().From(formed, graphs.UsingKey("teamId")).
    From(joined, graphs.UsingKey("teamId"), graphs.OnlyWhenExisting(), graphs.Increment("memberCount"))
a := graphs.UsingSourceKey("personId")
b := graphs.UsingTargetKey("teamId")
member := graphs.NewEdge[Membership](person, team).Named("MEMBER_OF").
    From(joined, a, b, graphs.SetFromContext("since", "occurred")).
    RemovedWith(left, a, b)
g := graphs.New("Organization", person, team, member)
```

- `Labeled("Worker")` overrides the node label; `Named` overrides the edge type. Keep graph and element names stable. Only use local events. `OnlyWhenExisting()` prevents an update from creating a missing node. `Detach()` removes incident edges when deleting the node; ordinary edge removal leaves both endpoints intact.
- By default the endpoints identify an edge. For concurrent memberships between the same endpoints declare `member.IdentifiedBy("id")` and pass `graphs.UsingIdentity("membershipId")` alongside both endpoint selectors on creation and removal.
- In `From` use `graphs.Set("name","displayName")`, `SetValue("active",true)`, `SetFromEventSourceID("origin")` or `SetFromContext("since","occurred")` to control property sources. Use `Add("volume","amount")`, `Subtract("volume","amount")`, `Increment("visits")`, `Decrement("remaining")`, `Count("updates")` or `Clear("note")` for compatible fields. Select only the mappings that apply to that event.
- For a view declaration, `tv := graphs.NewView[TeamSummary](team).Property("name").EdgeProperty("since")`; `pv := graphs.NewView[PersonSummary](person).Property("display",graphs.SourceProperty("name")).FollowsMany("teams",member,tv,graphs.Outgoing())`. `FollowsOne` is for a single related view, `Incoming()` for the reverse direction; `EdgeProperty` reads the traversed relationship. `Named("Directory")` overrides a view name. Attach with `g.WithViews(pv,tv)` before build. A view is declared and validated only: this SDK does not execute views, so read the graph with Cypher. An invalid view fails `Build` with `*graphs.ViewError`; `graphs.ViewReasonOf(err)` gives the stable reason (for example `graphs.UnknownNodeProperty`, `graphs.EdgeNotIncidentOnRoot`, `graphs.AmbiguousDirection` for a self edge without a direction, `graphs.RelationTargetNotAView` for a target missing from `WithViews`, `graphs.RecursiveView`).
- Default graph sink is Neo4j. Override per declaration with `g.UsingSink(graphs.InMemoryGraph)` for disposable tests or client-wide with `chronicle.WithDefaultGraphSinkType(kind)`. Check `d, err := g.Build()` and `registry.AddGraph(d)` before constructing the client. Registration is not evidence of delivery: wait for observer progress and query Neo4j with Cypher to verify updates, removals and replay.

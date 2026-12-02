# Render and prove a graph

Use a **whole-application Cratis render**. Graph schema, Chronicle projections and graph specs
are application-level artifacts; a scoped plan reports `STAGE-ESM-066` and emits none of them.
A graph-only state view does not need a read model just to host the projection declaration.
The graph records are under `Graphs/<graph>`. Keep all handler-bearing projections of one graph
slice-owned or all ownerless; mixing the two cannot be recovered together.

## Mapping and admission

Stage emits Chronicle's model-bound graph attributes, not a hand-written projector. Use a
PascalCase node label that is a valid identifier and unique generated names for nodes, edges
and their properties. A projection of a graph must be the sole owner of each element it builds.

| Modeled operation | What the rendered target does |
| --- | --- |
| Node key | Anchors the node on its declared key. An event-source concept key uses its underlying value. |
| Node `from` | Upserts by a direct event property, event-source identity or supported literal key. |
| Node `remove with` | Removes by an event property or source identity, not a literal. Use `detach` to remove incident edges too. |
| Edge endpoints | Use the source and target node keys; supply both keys in every upsert or removal handler. |
| Edge `identified by` | Use a declared edge property to distinguish edges with the same endpoints. Pass the identity in every handler. |
| `set` | Read a direct event property, event source, supported single-segment context value, or a text, boolean or whole-number attribute constant of the correct property type. |
| `add`, `subtract` | Read one direct event property. Products/factors are refused. |
| `increment`, `decrement` | Adjust the property by one. |

Do not map a key or edge identity again as an ordinary property. `clear`, nested value reads,
ambiguous generated names and nonexpressible handlers (including duplicate upserts for one event
on an element) are refused (`STAGE-ESM-062`). A modeled graph query, flat or collecting, also
refuses a full render (`STAGE-ESM-068`): the sandbox can execute it, but Stage does not generate
an endpoint for it. Preserve the query contract and agree on a hand-written implementation if
that endpoint is required; the running Cratis host exposes the tenant-aware `IGraphSession`.

## Start Neo4j with the rendered application

Set `NEO4J_PASSWORD` from your secret source in the environment of **both** Compose and the
application process before `docker compose up`. The generated Compose file requires it, starts
development Neo4j and configures Chronicle's Neo4j sink. Keep the same environment when launching
the host outside Compose. The host enables Neo4j and reads
`Cratis:Neo4j` settings: `Server`, `EventStore` (the application identity), `UserName`,
`PasswordSecret` (`NEO4J_PASSWORD`, the secret's name, not its value) and `DatabaseMode`.
Do not commit the password. The generated `Single` database mode is for development; use
`PerNamespace` with a server that supports multiple databases for namespace isolation.

## Prove graph behavior

A generated Debug spec uses Chronicle's `GraphScenario`: it seeds present `given graph` nodes
and edges via `SeedNode` and `SeedEdge`, appends `given` events followed by `when append` if
present, then reads and asserts `then graph`. A seed-only scenario asserts the seeded state.
Provide a seed or an event, name declared graph elements and properties, supply all event
fields and give the event source when the projection keys on it. Do not seed absent elements;
use absence in assertions. Malformed graph scenarios are diagnosed with `STAGE-ESM-064`.
Run the generated specs and smoke-test the real Chronicle sink against Neo4j. The sandbox's
reference-graph result is separate evidence, not a native spec or deployed store test.

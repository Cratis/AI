# Growing a Cratis application in Java

Use the JVM Chronicle and Arc libraries from Java. The annotations are Java-callable; do not use Kotlin coroutine call syntax in Java.

## Identity pinning and naming policy

Annotate the original event with `@EventType(id = "ParcelScanned")` before changing the record's name. Verify only the original ID and generation are registered and replay reads existing events. Use `@Reactor(id = "...")`, `@Reducer(id = "...")` and `@Projection(id = "...")` to retain stored observer IDs; preserve `eventSequence` when it is explicit, and the actual store, namespace and sequence even when inferred. Preserve `isActive` and `maxConcurrency` on reducers during a move. Set event `generation` or `tombstone` only for contract evolution or deletion-marker semantics.

Chronicle's `@io.cratis.chronicle.readModels.ReadModel(id = "parcel-summary")` pins the model identifier; Arc's `ReadModel` annotation has no `id`. `displayName` is only a label. The default container is the model ID. `options.withReadModelNamingPolicy(type -> ...)` returns options with a container-only policy; return the existing container name for the renamed class, not a new name if the old contents must remain reachable. Verify the observer and model separately.

## Identity drift and orphan observers

Not supported in this SDK: the C#/Elixir registration drift policy — capture the declarations and diff stored schemas, IDs and positions as an architecture gate. Use Chronicle MCP, Workbench or the CLI to inventory and remove confirmed orphans, not Kotlin's suspend calls or a fast-forward as a substitute for removal.

## Slice location and routes

Use Arc's `@Path("/api/shipments/status")` on a query method to keep its old URL during a package move. Descriptor-based routes can use `RouteOptions`. Align `ApiEndpointOptions` with proxy generation; use separate checks for endpoint paths, query subscription identities and generated imports. Call both the old client and the generated client against the running host.

## Discovery and dependency injection

`options.withArtifactsFrom("com.example.shipments")` restricts Chronicle artifact scans to the named package and descendants; include newly extracted packages on the host classpath. Configure JVM host bindings explicitly. Use `EventStoreSubscriptionsServiceJavaBridge.subscribe` for cross-store subscriptions and bind the observer to the producer's inbox, not a peer's event log or read model.

Not supported in this SDK: C# assembly-based origin/discovery attributes, MSBuild proxy controls or endpoint groups — use JVM package scanning and route metadata, and apply private access rules in the host/framework.

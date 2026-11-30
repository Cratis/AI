# Generate TypeScript clients from Java contracts

Apply `io.cratis.arc` in the Gradle project that owns the Java endpoints. The plugin configures the Java toolchain, Kotlin/JVM and KSP; generated handlers can be Kotlin even when all declarations are Java. It supplies `io.cratis:arc` and `io.cratis:arc-ksp` unless already declared. If managing dependencies yourself, set `cratisArc.manageDependencies.set(false)` and supply the runtime and KSP processor yourself; `dependencyVersion` otherwise defaults to the plugin's version.

Names are illustrative. For a Java producer with a registered `ReserveRoom` command, configure its `build.gradle.kts` (with the plugin version resolved by the project's plugin management):

```kotlin
plugins { id("io.cratis.arc") }

cratisArc {
    proxies { outputDirectory.set(layout.projectDirectory.dir("../web/src/generated")) }
}
```

Run `./gradlew :rooms:generateArcProxies` before compiling the frontend. `build` already depends on this task. It waits for KSP, classes and resources, then merges Arc manifests from main output and both compile and runtime classpaths. `moduleName` defaults to the Gradle project name; set `cratisArc.moduleName.set("RoomsService")` for a distinct root identity, not to filter out dependency manifests. No output directory means no proxy generation. For backend-only builds with an output directory configured, set `proxies.enabled.set(false)` inside `cratisArc`.

Look for `ReserveRoom.ts`, the types its payload and response need, and folder indexes. Type-check against the generated imports, including `@cratis/arc` and `@cratis/arc.react`. Inspect command validation and typed results; snapshot queries fetch, observable queries subscribe. Collection helpers for sorting, paging and observable changes do not add server capabilities. If a contract is absent, check the producer's KSP output and dependency manifests rather than editing the client.

## Wire types

How scalars, dates, enums, polymorphic types and maps travel as JSON and appear in TypeScript, and how to keep the JSON mapper aligned, is in [java-wire-types.md](java-wire-types.md). Read it before putting an enum, an interface-typed property, a `Map` or a `long`/decimal value in a contract.

A failed build reports `ARCKSP` codes; [java-diagnostics.md](java-diagnostics.md) lists every code with its cause and fix.

## Conditional Gradle options

Endpoint settings describe the host, not just client preferences. For example, **only if these match the host**, use this block inside `cratisArc`:

```kotlin
endpoints {
    routePrefix.set("rooms-api")      // default: api
    segmentsToSkip.set(2)            // drop two leading route segments; default: zero
    includeCommandNames.set(false)   // normally the command name is included
    includeQueryNames.set(false)     // normally the query name is included
    enableQueryHttpMethod.set(false) // host does not enable RFC QUERY; normally enabled
}
```

The plugin packages `META-INF/arc/endpoint-options.json` in main resources for Spring Boot's startup consistency check. A route mismatch is a host/build configuration problem; changing a generated URL fixes neither configuration.

Output choices are independent. Add only the entries needed inside `cratisArc`:

```kotlin
proxies {
    segmentsToSkip.set(1)            // trim output folders, not URLs; default: zero
    useProxyFileSuffix.set(true)     // ReserveRoom.proxy.ts instead of ReserveRoom.ts
    removeStaleGeneratedFiles.set(false) // retain obsolete generated files intentionally
    mapType("rooms.RoomCode", "string")
    mapType("rooms.FloorPlan", "FloorPlan", "@venue/maps")
    mapPackage("rooms.shared", "@venue/contracts")
}
```

Both segment counts must be nonnegative. Normally only changed content is rewritten and stale files bearing the generated marker are removed. Keep handwritten files outside the output tree. Exact `mapType` entries override built-in mappings; supply the third argument for a named import. `mapPackage` imports models by simple name instead of generating copies; the longest matching JVM package wins. The underlying `typeMappings` list takes `fully.qualified.Type=TsType[=npmPackage]`; `packageMappings` is a JVM-package-to-npm-package map. Ensure the frontend has the mapped exports and that their wire shapes agree.

To publish a model even if no operation reaches it, mark a concrete Java contract as an extra root:

```java
import io.cratis.arc.artifacts.ExportedType;

@ExportedType
public record RoomCapacity(int seats) {}
```

## Custom manifest build

Only use the CLI when your build already compiles the Java producer with Arc KSP. Put `io.cratis:arc-gradle-plugin` and its dependencies on the launcher classpath. Supply directories or JARs containing compiled manifest resources, not Java source paths:

```sh
java -cp "$GENERATOR_CP" io.cratis.arc.gradle.GenerateArcProxiesCli \
  --manifest-classpath "$PRODUCER_AND_DEPENDENCY_CP" --module-name RoomsService \
  --output-directory ../web/src/generated \
  --endpoint-options-output build/generated/arc-endpoint-options/main
```

`--manifest-classpath` accepts repeated entries or platform-separated paths. Match `--module-name` to KSP's `arc.moduleName`; verified shared fluent validators require a matching indexed root. Include the optional endpoint-options output directory in main resources to enable the same startup check as the plugin.

The CLI mirrors the Gradle defaults: `--route-prefix`, `--route-segments-to-skip`, `--include-command-names`, `--include-query-names`, `--enable-query-http-method`, `--proxy-segments-to-skip`, `--use-proxy-file-suffix`, `--remove-stale-generated-files`. Each takes a value; booleans require `true` or `false`. Repeat `--type-to-typescript rooms.RoomCode=string` or `--package-to-npm rooms.shared=@venue/contracts` for mappings.

## Not supported in this SDK

- No disabled-notice switch, generator incremental-state switch, native proxy check, watch or polling options. Invoke the Gradle task after edits; regenerate in a clean output directory and compare in CI.
- No logical namespace override, named endpoint-group filter, namespace roots, source co-location, type or namespace exclusions. Organize producer contracts and their dependency scope deliberately; use route and output trimming for leading segments only.
- No barrel suppression, custom header, import-extension switch, interface-output mode, scalar-subclass switch or framework-free emission. Consume the generated modules as emitted; use explicit mappings for externally owned types.
- No response override or client compatibility profile. Resolve response types in the backend contract and type-check the actual client.
- No availability manifest, server bindings module, client-only bindings inference, metadata check, validation projection report or public source-analysis pipeline. Use compiled manifests, inspect generated validators and test the served endpoints.
- No generator switch for adapter publication, OpenAPI or Screenplay companion files, or generated slice-location API. Use host registration and separate documentation tooling; identify the operation by its backend declaration and route.

# Generate TypeScript clients from a C# project

Build the project that owns the Arc endpoints. `Cratis` brings in `Cratis.Arc.ProxyGenerator.Build`; when using `Cratis.Arc` alone, reference the build package explicitly. Use the matching `@cratis/arc` client in the frontend. Names below are illustrative.

## Generate and verify

For an existing `ReserveRoom` command in `Venue.Rooms`, add this to `Venue.csproj`:

```xml
<PropertyGroup>
  <CratisProxiesOutputPath>$(MSBuildProjectDirectory)/../web/src/generated</CratisProxiesOutputPath>
</PropertyGroup>
```

Run `dotnet build Venue.csproj`. The after-build target passes the compiled assembly to the generator; make its project dependencies available alongside the assembly. Normal discovery starts with commands, queries and typed identity details and follows referenced models. Under default conventions, import `ReserveRoom` from `./generated/Venue/Rooms/ReserveRoom` in a module beside `generated`. Inspect the payload, result and `/api/venue/rooms/reserve-room` route, then type-check the frontend. Snapshot and observable query methods generate different clients; generated React helpers follow the query kind and cardinality, not the read model's name.

## Match the running endpoints

The generator does not configure the server or validate the two sets of settings. For conventional model-bound routes, these are **paired examples**, not required settings. The runtime key prefix is `Cratis:Arc:GeneratedApis:`.

| Build property and example value | Runtime property and matching value | Effect |
| --- | --- | --- |
| `CratisProxiesApiPrefix=services` | `RoutePrefix=services` | Replace `api`. |
| `CratisProxiesSegmentsToSkip=1` | `SegmentsToSkipForRoute=1` | Drop `Venue` from both URL and conventional output path; default drops none. |
| `CratisProxiesSkipCommandNameInRoute=true` | `IncludeCommandNameInRoute=false` | Omit the final command name. |
| `CratisProxiesSkipQueryNameInRoute=true` | `IncludeQueryNameInRoute=false` | Omit the query method name (not its read-model type). |

Names are included by default and restored when skipping would cause conventional same-kind namespace conflicts. Explicit `[Path("/rooms/free")]` from `Cratis.Arc.Queries.ModelBound` replaces the conventional route, without adding the prefix; apply to the command type, query method or read model (method wins). Controller actions use ASP.NET routing attributes instead.

- **Transport:** `[QueryHttpMethod(QueryHttpMethod.Query)]` selects HTTP QUERY for a model-bound query; `Get` requests GET, `Auto` negotiates. A method overrides its read model. This selects the generated client default, not which verbs the host accepts; callers can use `setHttpMethod`.
- **Group:** for `[EndpointGroup("staff")]` endpoints set `CratisProxiesEndpointGroup=staff` and use the host port assigned to that group. By default only the default group is generated. Method overrides type, type overrides assembly. Give each generated group its own output tree.
- **Location:** in TypeScript read `ReserveRoom.sliceLocation`, or use `SliceLocation.ofType(ReserveRoom)` / `SliceLocation.of(command)` from `@cratis/arc/reflection`. The owning namespace after root matching or trimming supplies module / intervening feature segments / slice; short paths fill deepest first. An output folder alias does not become a module.

## Choose outputs only when needed

These examples are MSBuild property assignments (e.g. `<CratisProxiesFramework>none</CratisProxiesFramework>` inside `PropertyGroup`).

- `CratisProxiesSkip=true` or `DisableProxyGenerator=true`: skip generation even with a destination. Leaving `CratisProxiesOutputPath` empty disables generation; `CratisProxiesSuppressOutputPathMessage=true` silences the empty-path notice.
- `CratisProxiesIncremental=false`: force discovery instead of reusing the fingerprint and recorded outputs under `$(IntermediateOutputPath)`. It does not disable the per-file write shortcut. For a damaged file, remove that generated file and rebuild.
- `CratisProxiesSkipOutputDeletion=false`: **recursively delete the entire output tree** before generating; use only on a disposable directory, with incremental reuse disabled for a forced reset. Normally the build keeps the directory but still removes stale generated-marked files. `CratisProxiesSkipFileIndexTracking` is forwarded but not parsed; it cannot retain orphans.
- `CratisProxiesUseSourceFileAsOutputFile=true`: group by C# source filename instead of per type when method debug info in an embedded or adjacent portable PDB identifies the document. Unresolved types (often enums) keep separate files.
- `CratisProxiesUseProxyFileSuffix=true`: write `ReserveRoom.proxy.ts`; update handwritten direct imports. Generated imports and barrels follow the suffix.
- `CratisProxiesSkipIndexGeneration=true`: skip writing folder `index.ts` exports. Keep handwritten barrels outside the output tree: skipping writes does not prevent cleanup.
- `CratisProxiesFileHeader=Venue contracts\n{fileName}`: emit comment lines with the generated filename substituted. Unset uses applicable C# `file_header_template` in `.editorconfig`, otherwise no custom header; `none` suppresses fallback, not tracking metadata.
- `CratisProxiesLibraryMode=true`: also collect public concrete types, interfaces and enums from project assemblies even without endpoint references. Open generic definitions are not concrete model roots.
- `CratisProxiesEmitInterfaces=true`: render plain model shapes rather than decorated classes. Use for data-only contracts, not where query/identity deserialization needs constructors. Command/query clients themselves remain classes.
- `CratisProxiesFramework=none`: omit React helpers but retain executable Arc client classes; default is React.
- `CratisAvailabilityManifest=$(MSBuildProjectDirectory)/obj/availability.json`: export discovered command/read-model parts, slice locations and availability gates for tooling. This does not enforce access.

## Map namespaces and types

Add only the needed MSBuild items. `Include` identifies the item; the named metadata configures generation.

```xml
<ItemGroup>
  <NamespaceRoot Include="rooms" Namespace="Venue.Rooms" Folder="rooms" />
  <TypeToTsType Include="seat-count" TypeName="Venue.Contracts.SeatCount" TsType="number" />
  <TypeToTsType Include="price" TypeName="Venue.Contracts.Price" TsType="Price" Package="@venue/money" />
  <AssemblyToPackageMapping Include="shared" Assembly="Venue.Shared" Package="@venue/shared" />
  <ExcludeType Include="scratch" TypeName="Venue.Contracts.Scratch" />
  <ExcludeNamespace Include="internal" Namespace="Venue.Internal*" />
</ItemGroup>
```

The longest matching namespace root redirects its subtree; `Folder=""` strips that prefix without replacing it. Use roots for layout changes without changing URLs. Map a CLR type only to a compatible wire shape; omit `Package` for inline TypeScript types, supply it for imported names. Assembly mappings reuse exports from a client package rather than emitting copies. Exclusions remove unwanted types/subtrees; compile callers to catch missing dependencies. No special setting is needed for indirect scalar concepts: a record derived via an intermediate `ConceptAs<string>` record maps to the underlying string.

## Compare output or inspect validation without publishing

Use the packaged executable directly with the same compiled input and generation arguments as the build. In these shell examples `generator` is the absolute path to `Cratis.Arc.ProxyGenerator.Build.dll` from the build task directory; `assembly` and `out` are absolute paths. This is not a globally installed CLI.

```sh
dotnet "$generator" "$assembly" "$out" --skip-output-deletion --check
dotnet "$generator" "$assembly" "$out" --validation-report=json --validation-report-file="$PWD/validation.json"
```

For a drift gate build the input with `-p:CratisProxiesSkip=true` first so the build does not repair the evidence. Reproduce all non-default build options, including project directory for header resolution. `--check` compares without writing: 0 clean, 2 drift, 1 error. Separately use `--validation-report=text` for human inspection or `json` for tooling; put any JSON report file outside the proxy output. Do not combine report and check. Neither uses incremental state. For direct **writing** calls pass `--skip-output-deletion` to avoid wiping the destination and optionally `--state-file=/absolute/path/to/state.json` outside it for incremental generation.

Projected literal rules (e.g. required, lengths, comparisons, regex) provide client feedback. Conditional rules, arbitrary predicates and injected-data checks remain server concerns. A clean projection report is not proof the command will execute. After changing a backend contract regenerate rather than patching the client.

## Not supported in this SDK

- Separate logical discovery namespace, independent conventional layout/route skip counts, configurable import extensions, or orphan retention: use CLR namespaces, layout roots, a compatible frontend resolver and separately archived output respectively.
- Generator override for ambiguous command result shapes or client compatibility profile: declare a concrete backend result and compile the generated client against the consuming packages.
- Server metadata publication, client-only source-binding inference, metadata drift check, adapter publication or endpoint-options resource: configure and test actual host registrations; compare a generated route to a live endpoint.
- Manifest-fed renderer, public staged source pipeline, watch/poll controls: invoke the compiled-assembly generator through builds; trigger builds from the development watcher if needed.
- Companion API description or Screenplay export from this target: use separate tooling for those artifacts.

## Common mistakes

- Building only the frontend after changing a backend contract: rebuild the configured endpoint project first.
- Editing generated payloads or routes: correct the contract or generator settings and regenerate.

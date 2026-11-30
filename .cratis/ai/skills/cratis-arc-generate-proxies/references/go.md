# Generate Go adapters and TypeScript proxies together

Use a handwritten client against the registered routes when the frontend contract is unverified. Arc.Go's generator has one tested profile for Arc, Arc React, and Fundamentals; that partial coverage does not establish compatibility with the current frontend packages. Choose generation only when the target frontend contract is verified, including any subscriptions the application uses.

The separately maintained generator module is not distributed with the root Go runtime release. If you can build tools from source, build `arc-gen` from a checkout of the released Arc.Go source, using the Go toolchain required by its tools module. From that checkout's `tools/` directory run `GOWORK=off GOTOOLCHAIN=local go install ./cmd/arc-gen`. If you can use only published packages, use the handwritten client instead.

In your application module, put `arc-gen.json` beside `go.mod`. Use your application's namespace and a fresh, dedicated client output directory. Names are illustrative. This profile is for an application whose artifact packages are under `features/`:

```json
{
  "formatVersion": 1,
  "name": "dispatch-frontend",
  "defaultNamespace": "Dispatch",
  "typescript": { "out": "web/src/api" }
}
```

Run `GOWORK=off GOTOOLCHAIN=local arc-gen -config arc-gen.json ./features/...`. Select the artifact packages, not the composition package. Check that it reports both adapter and TypeScript file counts and writes a client manifest and proxies. For each generated package, check the error from `RegisterArtifacts(builder)` before building the host. If you override `routes` in the profile, match the builder's route settings; the host refuses to build when they disagree.

Run the same command with `-check` before `./features/...` to detect stale files without rewriting them. Then compile the generated client against the frontend's actual dependencies and exercise the mapped calls and subscriptions it uses. This path emits Go adapters as well as TypeScript; it does not support proxy-only output.

## Declare and select the contract

For the complete directive catalog, supplying method dependencies, generating service registrations from constructors and the `arc-vet` declaration checker, read [Go: generator directives, dependencies and the declaration checker](go-directives.md).

For a snapshot, attach line directives to declarations in a selected package. For example:

```go
//arc:readmodel
type Bay struct { Number int `json:"number"` }

//arc:query
func (Bay) Available() ([]Bay, error) { return []Bay{{Number: 7}}, nil }
```

`Available` publishes a model-array query. A declared `observable.Source[[]Bay]` result instead describes a subscription; a raw channel does not. A `//arc:command` struct with `Handle` publishes a command; the client supplies the serialized fields, not the handler's dependencies. Supported command rules (presence, length and numeric bounds) project to client and server. Snapshot query string rules support presence and length; query defaults remain server-side. Observable-query validators cannot be projected. Do not infer server paging from a generated paging hook.

- `arc-gen -dir ./service -tags dispatch -config arc-gen.json ./features/...`: select packages in the owner module; without patterns the scope is `.` and without `-dir` loading starts in the working directory. Match build tags, GOOS and GOARCH to the host. The loader analyzes declarations without running application code.
- `-typescript-out web/src/generated` overrides `typescript.out` relative to the module. To generate adapters alone, omit both output settings. Do not turn `typescript.emitGo` off or pass `-emit-go=false` with TypeScript output; the CLI flag overrides the profile.
- `-bindings-config bindings.json` additionally selects constructor-service generation. For example, `{"formatVersion":1,"package":"example.org/dispatch/features/bays","interfaces":[{"service":"Allocator","implementation":"*LocalAllocator"}]}` selects an exact pair for eligible constructors. Wire generated services before consuming them; the profile does not supply external dependencies.

## Customize the profile only when needed

The following are JSON members, not additional command-line flags. Use only the changes your host and frontend require.

- `"packageNamespaces":{"example.org/dispatch/shared":"Dispatch.Shared"}` assigns a logical namespace to an import path, including reachable dependency models. Alternatively put `//arc:namespace Dispatch.Yard` in a package doc comment. Do not infer namespaces from directories; without a namespace a declaration can be global. Dependencies do not receive adapters.
- `"routes":{"routePrefix":"yard","segmentsToSkip":1,"includeCommandName":false,"includeQueryName":false,"enableQueryHttpMethod":false}` illustrates replacing the `api` prefix, dropping a leading logical segment, omitting operation names and disabling HTTP QUERY. Defaults trim nothing, include both names and enable QUERY. Use only settings that resolve unambiguously for the whole catalog. A deployment base URL is a separate client runtime setting.
- `"clientHttp":{"Dispatch.Bay.Available":"Get"}` selects the client method by read-model and query identity. `Get`, `Query` and `Auto` must agree with the exposed methods. A `//arc:query http=QUERY` declaration implies `Query`; don't pair it with `Get`, `Auto` or disabled QUERY.
- Inside `typescript`, `"segmentsToSkip":2` trims output paths instead of URLs (otherwise inherits route trimming). `"namespaceRoots":[{"namespace":"Dispatch.Shared","folder":"common"}]` replaces the longest matching namespace prefix instead of trimming. `"proxyFileSuffix":true` emits `.proxy.ts` rather than `.ts`; imports are relative and each directory gets a sorted, nonrecursive barrel.
- Inside `typescript`, `"excludeTypes":["Dispatch.ResetBay"]` omits an exact public identity; `"excludeNamespaces":["Dispatch.Internal"]` omits a logical subtree. Neither changes routing or authorization; excluding a required reachable model can fail generation.
- `"typeRoots":["example.org/dispatch/features/bays.BayStatus"]` adds a named compiler type not otherwise reachable. Use a Go import path here, not the client namespace.
- `"responses":{"Dispatch.ReleaseBay":"value"}` disambiguates an existing command result; `none` means no client payload. A void command cannot promise a value. Prefer a statically typed return such as `commands.Outcome[T]` when it expresses the actual contract.
- `typescript.clientVersion` is a compatibility guard, not a package installer or a version range. Omit it for the built-in profile; any explicit value other than the generator's one accepted profile fails. It does not check installed dependencies.
- For companion outputs, use `formatVersion: 2`. For OpenAPI supply `"openapi":{"title":"Dispatch API","version":"1","out":"api/dispatch.json"}`, `"server":{"runtime":"arc-go"}` and the wire assertions that match the host (for example `"responseFields":{"Cratis.ValidationResult":{"state":{"absent":true}}}`). `-openapi-out api/public.json` overrides the document location, not the contract. For partial Screenplay metadata use `"screenplay":{"out":"api/dispatch.play"}` or `-screenplay-out api/dispatch.play`. Neither replaces the generated client.

## Publish and check safely

Use one writer and a dedicated output root per profile and package/tag scope. Commit the generated artifacts and `.arc-gen-manifest.json` with the inputs; use `-check` in CI for missing, changed or obsolete output. Generation removes only its own verified stale files. An existing adapter-only output cannot simply be adopted for mixed generation. If publication is interrupted, preserve `.arc-gen-pending.json`, fix the cause and rerun the same invocation with unchanged inputs; check mode detects but does not repair interruptions.

## Not supported in this SDK

- Endpoint groups, a disabled-generation notice switch, an incremental-state switch, watch and polling: choose explicit package patterns and invoke generation or `-check` from the build or an external watcher.
- Source grouping/co-location, barrel suppression, stale-file retention, file headers and import-extension controls: keep the generated directory generator-owned; place handwritten exports, notices and compatibility wrappers outside it.
- Model-interface or framework-free publication, arbitrary type/package substitution and scalar-subclass overrides: consume the generated per-type classes and supported scalar mappings. `sourceGrouping`, `interfaces`, `library` and custom `imports` are not supported projection modes. For an opaque codec or incompatible client, expose an explicit wire DTO or write the client against the endpoint.
- Availability export, separate server metadata, client-only inference, metadata-only checks, slice-location metadata, validation projection reports and endpoint-options resources: use generated Go registrations, host build checks and the generated client itself. The ownership manifest is not availability metadata. Test validation and authorization against the server.
- Manifest input, public programmatic rendering and proxy-only output: call the CLI on Go declarations and register the accompanying adapters, or use a handwritten client.

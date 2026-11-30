# Programmatic Cratis planning

Use `cratis render` for delivery. Use `Cratis.Stage.Rendering.Cratis.CratisRendering` when
integrating the planner into your own source tooling. Planning is not publication.

## Plan sources or scaffold

- `PlanFrom(PlaySources, PlanSelection, CratisPlanOptions)` compiles all input, then plans only
  selected artifacts without scaffold. `PlaySources` takes the stable root, file/folder paths and
  optional `CatalogPath`. Pass a cancellation token for interactive work. Pass `LoadedSemanticModel`
  instead of `PlaySources` to reuse a compiled model, execution plan and attachments without I/O.
- `PlanSelection` unions `PlanSelectionEntry.Module`, `Feature` and `Slice` entries. Use exact
  authored path segments, not generated paths or normalized identifiers.
- `PlanScaffold(CratisPlanOptions)` plans the host without a model; leave `Domain` empty. A supplied
  profile can carry locale strings, but Scene output needs an application-scope model plan.
- `PlanRepository(CratisRepositoryPlanOptions)` plans the shared repository files for services using
  `ServiceLayout`. Pass `RepositoryName` and service project names (`Services`), all dot-separated
  C# identifiers; `Composition` is reserved. Carry the repository's recorded `ProfileVersion`
  when re-planning it.
- Read `CratisPlanResult.Diagnostics`, `Outcome`, `Refusals`, `ImplementationGaps`, `RequiredRemovals`
  and the planned artifacts. `Success` means no error diagnostics, not complete or runnable output.

## Choose source-plan options

| `CratisPlanOptions` input | What to choose and when |
| --- | --- |
| `ApplicationName` | The semantic identity; preserve it for an existing application. |
| `ProjectName` | Project/solution name; use an override only for a filesystem/build naming need. |
| `RootNamespace` | The C# namespace used by generated types and proxies. Keep it stable across renders. |
| `Domain` | Optional nested placement such as `Shipping/Tracking`; keep the stored placement for existing slices. |
| `ImplementationGaps` | Leave unset: selecting `Stub` does not enable general stub rendering for this target. |
| `Refusals` | `RenderAround` opts into the supported specification omission policy; it is not a general error bypass. |
| `Strict` | Reject validated degradation and prevent eligible event-owner omission. Review refusals as well as acceptance. |
| `RepositoryRoot` | Include repository CI files when the application itself owns a new repository root. |
| `ServiceLayout` | Place the service under `Source/<ProjectName>/`; use `PlanRepository` for shared files. Incompatible with `RepositoryRoot`; does not move an existing application. |
| `FileHeader` | Supply plain lines without comment markers, line breaks or control/formatting characters for generated code. |
| `SignedForwardedIdentity` | Enable signature verification for modeled AuthProxy identity. The signing secret is environment-supplied; still isolate the backend from direct traffic. |
| `UserInterface` | Emit shared UI for the current selection plus the named slices whose code/proxies already exist; an empty selection adds none. Keep the same composition set for the same installed state. |
| `UserInterfaceDomains` | With `UserInterface`, add slices whose proxies already exist in other `UserInterfaceDomain` placements. Name each domain once and assign a slice to one domain only. |
| `Profile` | Supply a complete immutable target profile matching the application/project choices; leave domain placement to `Domain`. Do not duplicate options carried in the profile, such as a header or explicit refusal policy. |
| `ProfileVersion` | Reuse the existing scaffold profile identifier rather than silently switching profile. An unknown identifier refuses planning. |

## Compose a profile for a compiled model

- `CreateProfile(applicationName, CratisRenderingOptions, …)` resolves an immutable scaffold profile.
  `CratisRenderingOptions` takes `ProjectName` and `RootNamespace` and carries `ImplementationGaps`,
  `Refusals`, `Strict`, `RepositoryRoot`, `ServiceLayout`, `SignedForwardedIdentity` and `FileHeader`.
  Choose the applicable overload to preserve the composed `SceneApplication`, locale files/default
  locale, approved packages and recorded scaffold dependencies.
- `ShippedPackageNames` identifies reserved names. `CatalogWith` adds approved manifests to the
  shipped Scene catalog; `ResolveProfileInputs` returns composition findings to fix before planning.
  `ListsPrimeReact` recognizes a UI package selection that lists PrimeReact.
- `WithScreenPartitions` preserves screen ownership from the same compilation for scoped output.
- `WithAuthoringMetadata` carries authored metadata from that compilation into the profile.
- `WithRealization` carries modeled providers, personas, onboarding and other realization inputs;
  the compilation overload also carries named sinks and passive read models. Pass the physical
  model root for assets associated with the realization.
- `WithModelAssets` attaches binary assets from the physical model root independently of realization.
- `WithSinks` selects the compiled named stores for read models/graphs; portable model bytes alone
  do not carry those choices.
- `WithPassiveReadModels` preserves explicitly passive read models from the compilation when
  working with portable model bytes.
- `WithSourceLineMapping` maps inline bodies to authored `.play` lines using the model root
  relative to the destination and either the compilation or document identities and display paths.
- `CreateNewApplicationProfile` opts a confirmed new application into self-reducing read models and
  model-bound projections; never use it to replace an existing application's recorded convention.
- `WithReducerConvention` preserves the input resolved by `ReducerConventionInput.Read`; it does
  not migrate already published reducers.
- `WithReducerMigration` supplies evidence from `ReducerMigrationEvidence.FromExistingFile` for
  each classic reducer to remove; the publisher must support those removals atomically with writes.

`Plan(model, executionPlan, scope, options)` uses the matching compiled model and execution plan.
Use its attachment overloads for the same compilation's implementation requirements, resolved
bodies keyed by requirement identity, loader diagnostics and typed contexts. To retain a custom
composed profile in a low-level call, pass it on `ArtifactRenderRequest` to
`CratisArtifactRenderPlanner.Plan` together with the model, execution plan and scope.

Use `CheckPublication(plan, readExistingFile)` against the actual destination to check stored
render policy and event ids before publishing. It is not a writer or a substitute for checking
manifest ownership and recovery; do not bypass the CLI's publication protections.

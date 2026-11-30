# Acceptance evidence in a .NET host

Use these in-process APIs only when a .NET tool or test must compute acceptance evidence itself. The Screenplay CLI remains the default; it runs the same comparison, baseline check and manifest export. Everything here is in the `Cratis.Screenplay` package. Names in the examples are illustrative.

## Open a model root

`ScreenplayModelRoot.Open(root)` (namespace `Cratis.Screenplay.Workspaces`) returns a `ScreenplayModelRootOutcome` with `Success`, `Workspace`, `Identities`, `ReleaseBaseline`, `FailureKind` and `Reason`. Expected refusals arrive in `FailureKind`: `PersistedIdentitiesRequired` when `.screenplay/identities.json` is absent, `PendingOperation` while recovery is pending, and `IdentityStateConflict` for a corrupt identity file. Use `ScreenplayModelRoot.OpenForReleaseBaselineCheck(root)` before a release-baseline check. A workspace's `Compilation` is the whole-application semantic compilation, with diagnostics when the source does not bind.

## Compare two revisions

`ModelComparison.Compare(before, after)` (namespace `Cratis.Screenplay.Comparison`) returns the same `ModelDifference` that `screenplay diff --format json` prints. Build each side with `ComparedModel`:

- `ComparedModel.WithIdentities(workspace)` — match by persisted identity, so renames and moves read as one change.
- `ComparedModel.WithoutIdentities(workspace)` — force address matching.
- `ComparedModel.FromSources(applicationName, sources)` — compile in-memory sources keyed by file path; always address matching.
- `ComparedModel.FromWorkspaceExport(json)` — a workspace export, with its identities.

Two identity-bearing sides from different applications throw `IncompatibleModelIdentities`.

```csharp
using Cratis.Screenplay.Comparison;
using Cratis.Screenplay.Workspaces;

var accepted = ScreenplayModelRoot.Open("accepted/helpdesk");
var candidate = ScreenplayModelRoot.Open("candidate/helpdesk");
if (!accepted.Success) throw new InvalidOperationException(accepted.Reason);
if (!candidate.Success) throw new InvalidOperationException(candidate.Reason);

var difference = ModelComparison.Compare(
    ComparedModel.WithIdentities(accepted.Workspace),
    ComparedModel.WithIdentities(candidate.Workspace));

var breaking = difference.Events.Where(change => change.ContractBreaking);
```

`ModelDifference` has `Matching`, `Complete`, `HasSemanticChange` (true for a known change, false only when complete, otherwise null), `BeforeExecutable`, `AfterExecutable`, `Declarations`, `Members`, `Events`, `Enumerations`, `Specifications`, `Dependants`, `Identities`, `Slices`, `Sections`, `NotCompared` and `AgentExposure`. `AgentExposure` has its own `Complete` and `HasExposureChange`; the structural verdict does not include it.

## Check released event revisions

`ReleaseBaseline.Check(workspace, baseline)` returns a `ReleaseBaselineResult` with `Success`, `Kind`, `Violations` (`Kind`, `Event`, `Revision`, `Path`), `Failure` and `Reason`. Pass the outcome of `OpenForReleaseBaselineCheck`:

```csharp
var root = ScreenplayModelRoot.OpenForReleaseBaselineCheck("candidate/helpdesk");
if (!root.Success) throw new InvalidOperationException(root.Reason);

var result = ReleaseBaseline.Check(root.Workspace, root.ReleaseBaseline);
```

`root.ReleaseBaseline.Status` is `absent`, `valid` or `unreadable`. An absent baseline has nothing to compare, so check the status before treating success as release evidence. Admission (`ReleaseBaseline.Admit`) is a release step; use `screenplay baseline admit` for it.

## Project the agent allowlist

`AgentCapabilityManifest.From(workspace.Compilation)` (namespace `Cratis.Screenplay.Agents`) returns an emission with `Manifest`, `Refusal` and `Operation`. `Manifest` is null when `Refusal` is `CompilationErrors`, `NoAgentsBlock` or `DescriptionTooLong` (`Operation` names the entry). `AgentCapabilityManifestJson.Write(manifest)` returns the portable `screenplay-capability-manifest/1` bytes that `screenplay export --format capability-manifest` writes.

## Check generated values against their rules

`RuleConsistency.Check(concept)` (namespace `Cratis.Screenplay.Semantics.Generation`) takes a `SemanticConcept` from the bound model's `Application.Concepts` and returns one `RuleConsistencyResult` per validation rule, in declared order. `Status` is `Proven`, `Refuted` (with a violating `Witness`) or `Unproven` (with a `Reason`). A concept without a `generate` line is checked as a generated UUID. The compiler already reports these outcomes as diagnostics; call this only when a tool needs the per-rule result.

Three neighbouring checks in `Cratis.Screenplay.Semantics` answer different questions; none of them is a proof, and none replaces compiling the whole model:

| Call | Answers |
| --- | --- |
| `SemanticConceptCheck.Check(concept, utcAssessmentYear)` | Is this one concept declaration sound? Takes a `ConceptSyntax` or a `SemanticConcept` (pass null for the current year) and returns `Findings` (code, severity, target), the `Proofs` above, `Support` and `RequiredVersion`. |
| `SemanticValidationRules.Check(concept, value)` | Does this concrete `SemanticValue` satisfy the concept's rules? One `SemanticRuleCheck` per rule with `Status` `Satisfied`, `Failed` or `NotEvaluable` and a `Message`. An overload takes a single rule. |
| `GenerationStrategyCatalog.All` and `Find(name)` | Which generation strategies exist, with their primitives and options. `Find` is case-sensitive and returns null for an unknown name. |

## Run one specification

`new SemanticSpecificationRunner().Run(compilation, specificationId)` (namespace `Cratis.Screenplay.Semantics.Execution`) runs one specification in the reference evaluator against a bound `SemanticCompilation` (a workspace's `Compilation.Value`) and returns `Passed`, `Execution` and `Failures`. It does not select, count or classify `unsupported` scenarios or plan issues; gate acceptance on `screenplay test --format json`.

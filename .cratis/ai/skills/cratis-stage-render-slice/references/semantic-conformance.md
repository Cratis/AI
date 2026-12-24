# Gate a renderer's round trip with the semantic loss ledger

`Cratis.Screenplay.Conformance` is a source-only test-support package. The round trip lives in the
renderer repository, in a specification project that is never packed and that references the source
adapter's published package with `PrivateAssets`. Adapter repositories do not host it. The package
compiles into the test project (C# 12+, .NET 10+) and adds no runtime assembly. Use the same version
as the renderer's Screenplay packages. The packaged sources are marked as generated code, so a project
that treats analyzer warnings as errors needs no extra build configuration for them.

```xml
<PackageReference Include="Cratis.Screenplay.Conformance" Version="X.Y.Z" PrivateAssets="all" />
```

The test owns the ledger file, the round trips and the eligible fixture set; the package only
compares and reconciles.

## Gate on the whole verdict

```csharp
using var stream = File.OpenRead("semantic-loss-ledger.json");
var ledger = SemanticLossLedger.Load(stream);
var verdict = ledger.Reconcile(observations, requireCompleteRun: true, eligibleFixtures);
Assert.True(verdict.IsClean, string.Join("\n", verdict.Findings));
```

- `IsClean` is true only when `Findings` is empty. `Findings` combines every list: `Malformed`,
  `Unledgered`, `Stale`, `Unexplained`, `Uncited`, `OverBudget`, `Vacuous`, `Orphans`,
  `IneligibleExclusions`, `ObsoleteExclusions` and `Unobserved`. Checking one list, or counting
  differences, lets the others pass.
- Choose the eligible fixture set before rendering, never from the fixtures that happened to render.
  Pass that set unchanged: do not add the ledger's exclusions to it, and do not drop eligible
  fixtures the ledger excludes. Leave excluded fixtures out of the observations. Observing an
  excluded fixture fails any run; excluding a fixture that is not eligible fails a complete run. The
  parameter is optional in the signature, but a complete run without it fails.
- A complete run must observe every eligible fixture the ledger does not exclude, observe at least
  `minimumFixtureCount` fixtures and compare at least one recovered model.

## Keep the ledger honest

- Each loss names `fixture`, `change` (`missing`, `unexpected`, `changed`, `uncompilable` or
  `diagnostic`) and `direction` (`render` or `adapter`), plus exactly one of `issue`
  (`owner/repo#123`) or a nonempty `byDesign` reason. `missing`, `unexpected` and `changed` also need
  the exact `path`. `diagnostics` lists the codes the loss cites; leaving it out means empty.
  Wildcard paths and malformed entries never reconcile clean.
- A loss with empty or missing `diagnostics` is silent. It must carry an `issue`, never `byDesign`.
  To accept it by design, cite a diagnostic code that explains it. Use an existing code if one
  applies; otherwise make the renderer or adapter emit one.
- A `diagnostic` entry matches only through its codes: it must cite at least one code that occurred
  in the fixture for its direction, or it is stale. An `issue` alone does not reconcile it.
- Every cited code must occur in the same fixture for the entry's direction. An `uncompilable` entry
  may also cite codes from compiling the recovered source.
- Every renderer or adapter warning or error must be cited by an entry for the same fixture and
  direction. Informational diagnostics and recovery compiler codes need no citation.
- Entry, by-design and exclusion counts may not exceed the ledger's `budget`.
- An entry for an observed fixture that matches nothing is stale: remove it once the loss is fixed.
  An entry for a fixture the run did not observe is an orphan in a complete run. A partial run does
  not report it as orphan or stale, but it still counts toward the budget and must still be well
  formed and not a silent `byDesign` loss. Do not delete entries for fixtures you skipped while
  debugging.

## Debug one fixture

Use `requireCompleteRun: false` in a separate local test. A partial run skips the minimum and the
eligible set, but it must still execute at least one fixture. Keep CI on the complete run, and never
lower `minimumFixtureCount` to make a local run pass.

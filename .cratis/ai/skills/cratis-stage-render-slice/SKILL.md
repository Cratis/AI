---
name: cratis-stage-render-slice
description: Use when rendering an accepted Screenplay model, or selected modules, features or slices of it, into application code with cratis render - checking renderability, planning with --check, reviewing ownership, publishing, re-rendering safely, migrating a reducer or the scaffold profile, adding hand-written code at the customization seams without editing generated startup or scaffold configuration a re-render can overwrite, and proving the rendered target. Not for implementing a slice by hand (use cratis-platform-deliver-slice), trying a model without an application (use cratis-stage-run-sandbox), choosing between rendered and hand-written code (use cratis-platform-build-application), or authoring the model itself.
compatibility: Requires the Cratis CLI and the toolchain named by the rendered application's README.
---

# Render a model into an application

## Contents

- What rendering is
- When to render
- How a render behaves
- Default path
- Capability catalog
- Where hand-written code goes
- Report

## What rendering is

Stage is the renderer bundled with the `cratis` CLI. `cratis render` compiles `.play` source as one
logical application, asks a bundled target to plan the admitted artifacts, and
publishes that plan into a destination whose ownership it records. Rendering the same model again
converges: unchanged files keep their bytes, managed files the model no longer needs are removed, and
files the renderer did not write are never touched.

Two targets are compiled into the CLI; nothing else can be plugged in:

- `cratis` (default): a .NET application on Arc and Chronicle with a React frontend, and
  specifications beside each slice.
- `axon` (experimental): a Java application on Axon Framework, backend only.

For Cratis SDK applications, rendering produces C# only, so a Python service is not rendered.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

Names below (`model`, `out`, `Shop`, `Orders.Placing.PlaceOrder`) are illustrative.

## When to render

| Situation | Route |
| --- | --- |
| An accepted model covers the scope and the renderer admits it | Render it (this skill) |
| The renderer refuses a construct the slice needs | Keep the model; implement that scope by hand (`cratis-platform-deliver-slice`) |
| You want to exercise the model without an application | `cratis-stage-run-sandbox` |
| You are deciding between rendered, AI-refined and hand-written code | `cratis-platform-build-application` |

A refusal is never permission to remove a rule or outcome from the model.

## How a render behaves

**Pipeline.** The whole source set compiles and binds even for a scoped render. Then the CLI
checks executability, plans the selected artifacts and checks publication into the real destination.
A slice-local `PLAN-*` failure can narrow the execution plan with warnings; strict mode refuses it.
A planning refusal publishes no new plan. The destination has managed slice files, adjustable
scaffold and application-owned files; see [ownership and recovery](references/review-render-plan.md).
Never edit generated slices or take over unmanaged files.

**Identity.** The application identity is `--name` (or the workspace's name), never the destination
path. Project name and namespace are separate overrides. When the model root holds persisted
identities (`.screenplay/identities.json`), the render uses them, so ids stay stable across renders.
Before every `cratis`-target publication the stored event type ids in the destination are compared
with the plan; a changed id is refused (`CLI-RENDER-016`) and `--force` cannot bypass it. To rename
an event, pin its `id` in the model.

**Gaps.** Success does not prove completeness. A specification can be omitted and reported without
a placeholder; an eligible unsupported event can take its dependent owners out of the plan; a
query with an unverified performer can still have an emitted endpoint that throws. See [how to
account for each kind of gap](references/review-render-plan.md). Strict mode disables event-owner
omission and can refuse planning (exit `5`); for publishable plans it can reject recorded degradation
after publication or check (exit `9`). Neither strict success nor a build replaces gap review.

**Evolution.** With the `cratis` target, a new destination gets self-reducing read models; an
existing application keeps classic reducers until you migrate each read model. A re-render keeps the scaffold profile the
application was rendered with until you opt in to the newest. Changes to admitted event revisions are
reported as release-baseline warnings (`STAGE-BASELINE-001` to `004`) that never change the exit code.

## Default path

1. **Start from the accepted handoff** (`cratis-screenplay-handoff-slice`): full source, its revision,
   the application name, the scope and the outcomes the target must demonstrate.
2. **Preflight a whole-application Cratis delivery** with `cratis screenplay validate model --executable --target cratis --name Shop -o plain --min-severity warning`.
   In a plan, validate or render loop add `-o plain --min-severity warning` (CLI 3.169.0 or newer): it prints only errors and warnings, roughly a twentieth of the default output, and does not change validation or exit codes.
   It always plans the whole application and rejects a validation scope, including one from a gate
   file. For scoped delivery, use the scoped check in step 3 for target admission instead.
3. **Plan against the real destination.** For a new application use an empty destination separate
   from the model folder; do not scaffold it from a project template first, because those files are
   unmanaged and collide with planned paths.

   ```sh
   cratis render model --name Shop --destination out --check -o plain --min-severity warning
   ```

   When the handoff covers part of the application, keep the name and add the approved scope as
   `Module[.Feature...][.Slice]`, without the application name:

   ```sh
   cratis render model --name Shop --destination out --scope Orders.Placing.PlaceOrder --check -o plain --min-severity warning
   ```

   `CLI-RENDER-014` names declarations the scope needs that no published slice owns yet; agree before
   widening the scope to include their slices, then check again.
4. **Review the plan** with [review the render plan](references/review-render-plan.md). Exit `6` means changes are pending,
   `0` that the destination is current, `5` a refusal; a refusal is not an empty plan. Never reach for
   `--force` to get past edited or colliding files.
5. **Publish when requested.** If the request asked for the render and the checked plan has only expected
   writes, repeat the exact command without `--check`. Ask first if it removes files, overwrites hand-edited
   files or exceeds the request. If inputs or destination changed, check again first. Compare the result
   with the checked plan, including deletions, then rerun the check: it must exit `0`.
6. **Reconcile the whole delivered slice.** Account for every modeled contract and scenario against
   generated code and executable specs. Read diagnostics and gap reports even after exit `0`; record
   the requirement, missing behavior, owner and unmet check. See [the reconciliation checklist](references/review-render-plan.md).
7. **Fill a gap in the model first.** An implementation body attached to the model
   (`cratis-screenplay-declare-slice`) is rendered and survives every render. Only when the model owner
   agrees it does not belong there, use a seam in `Customizations/` (below).
8. **Prove the target.** See Build and prove the target in your language reference. Run the generated
   specs and smoke-test the running target. For modeled screens, [prove UI parity in a browser](references/review-render-plan.md)
   before claiming fidelity; a build is not evidence of UI parity. Render again into a comparison
   copy and rerun the tests before calling hand-written work safe across renders.
9. **Keep it converged.** Commit the managed files, `.cratis-render.json` and
   `.cratis/stage/rendering.json`; never `.cratis-render/`. In CI run the same render with `--check`
   (exit `6` is drift) and `cratis screenplay baseline check model`, which fails when an admitted event
   revision changed or disappeared.

## Capability catalog

### Input and identity

- `PATH` - a `.play` file, or a folder that is one application (default: current directory). The
  model root is the folder, or a file's parent; use a dedicated folder.
- `--workspace <FILE>` - render a canonical Screenplay workspace file instead of `PATH` (at most
  32 MiB). Keeps the workspace's name and identities. Mutually exclusive with `PATH`.
- `--name <NAME>` - application identity. Required for `PATH`; optional with `--workspace`, where it
  must equal the workspace name. In PATH mode it starts with an ASCII letter or `_`, then only ASCII
  letters, digits or `_`. Match any persisted root's saved name (`CLI-RENDER-018`).
- Persisted identities - `.screenplay/identities.json` in the model root is used automatically. An
  unopenable root is refused (`CLI-RENDER-017`); fix it through the Screenplay workspace workflow,
  never by deleting identities.
- Implementation files - `file` bodies referenced by the model are read from beneath the model root.
  Escaping, linked, missing, oversized or non-text files warn (`PLAY0430` to `PLAY0434`); a missing or
  changed required body blocks (`STAGE-ESM-020`).
- `--baseline <FILE>` - release baseline for `--workspace` only, overriding
  `.screenplay/release-baseline.json` beside the workspace file. `PATH` renders always use
  `<model-root>/.screenplay/release-baseline.json`; passing `--baseline` with `PATH` exits `5`.

### Targets

- `--target cratis` - the default; omit it. Admits the audited executable-model versions only; a model
  outside them is refused before rendering (`CLI-RENDER-004`).
- `--target axon` - only when the result must be Java on Axon Framework. Experimental (warns
  `CLI-RENDER-029`), backend only. It ignores reducer input, reducer migration and `--package-set`
  (`CLI-RENDER-030`), and refuses `--repository-root` (`CLI-RENDER-032`), `--upgrade-profile`
  (`CLI-RENDER-034`) and models with compiler exclusions (`CLI-RENDER-036`). Review `UNSUPPORTED.md`
  when present and disabled specifications; strict Axon unsupported constructs are planning errors.
  See Build and prove the target in your language reference.
- Graphs - [Graph rendering](references/graph-rendering.md) requires whole-application Cratis scope
  and Neo4j. Modeled graph queries refuse rendering even when they work in the sandbox.
- Case tables - one generated Cratis specification per named case; check normalized names for collisions.
- Reaction effects - [check ordering and refusal branches](references/review-render-plan.md) before mixing direct events and commands.
- Scoped projection keys - set the key once; only exact `from`-mapping restatements of a scalar key are admitted.

### Scope

- `--scope <ADDRESS>` - repeatable; render only these modules, features or slices. The address has no
  application prefix. Unknown names: `CLI-RENDER-011`; an address that names a feature and a slice:
  `CLI-RENDER-012`; a policy layout needing one whole-application render first: `CLI-RENDER-013`; a dependency
  owned by an unpublished slice: `CLI-RENDER-014`.
- Scoped behaviour - the first scoped publication to a destination without a manifest adds the plain
  scaffold but no default Scene. Later scoped renders leave the scaffold and other scopes' files
  alone and delete only stale files owned entirely by the selection. Renderer refusals in unselected
  slices do not block. Release-baseline warnings still cover the whole application.

### Naming and generated files

- `--destination <DIRECTORY>` - where the application is published. Defaults to `./out`; always pass it.
- `--project-name <NAME>` - project and solution name (Java artifact name for `axon`) when it must
  differ from the application name. Does not change identity.
- `--root-namespace <NAMESPACE>` - root namespace (Java package for `axon`); defaults to the
  application name independently of `--project-name`. Invalid overrides: `CLI-RENDER-002`.
- `--file-header <LINE>` - repeatable licence or copyright line written as a comment at the top of
  every generated code file; `{year}` becomes the current UTC year. Use the same header every render;
  changing it rewrites every managed code file.
- `--file-header-file <FILE>` - the header kept in a text file, one line per header line. Mutually
  exclusive with `--file-header`.
- `--repository-root` - `cratis` only: also generate repository CI files (a build workflow and a
  dependency-update configuration), only for a fresh repository root the scaffold owns. It never
  takes over existing files.
- `--package-set <FILE>` - approve custom runtime UI packages beyond the shipped catalog; use the
  [package-set document shape](references/review-render-plan.md) when composing a custom UI.

### Publication control

- `--check` - plan and check against the destination without writing or recovering anything. Use
  before every publication and in CI.
- `--force` - only with approval: replace a managed file someone edited. Never overwrites an
  unmanaged file, deletes an edited stale file, or bypasses event-id or managed-configuration checks.
  With `--check`, previews the forced render.
- `--keep-scaffold-edits` - keep scaffold files someone edited (`Program.cs`, project files, frontend shell)
  and render the model changes, with a note per kept file. Not with `--force` or `--upgrade-profile`.
- `--strict` - refuse selected execution-plan failures, Cratis owner omission and Axon unsupported
  constructs at planning (`5`); reject recorded degradation on a publishable plan after check or
  publication (`9`). Use to enforce the target's strict acceptance policy, not as a completeness audit.

### Evolving a rendered application

- `--migrate-reducer <READMODEL>` - repeatable; move one read model, by `Module.Feature.Slice.ReadModel`
  address or semantic id, from a classic reducer to a self-reducing read model that keeps its observer
  identity, so nothing replays; the classic reducer file is deleted with the render. Whole-application
  renders of an existing destination only, never with `--scope`; one way. Migrate only when every
  machine and CI job that renders the destination runs the current CLI. Refusals: `CLI-RENDER-025`
  and `026`, and Stage's `STAGE-REDUCER-001` to `005`.
- `--upgrade-profile` - `cratis` only: move an existing application to the newest scaffold profile;
  edited managed scaffold files are refused unless `--force`. Not with `--scope` (`CLI-RENDER-035`).
  An ownership manifest that cannot be read refuses any `cratis` render (`CLI-RENDER-033`).
- Reducer configuration refusals - unreadable, edited, missing or foreign `.cratis/stage/rendering.json`:
  `CLI-RENDER-021` to `024`. Restore the original file, or remove one the render did not create
  (`024`); `--force` does not help and the convention of an existing application cannot be changed
  by editing it.

### Output, diagnostics and exit codes

- `--output` - `json` or `json-compact` for a receipt with path, source and recovery details;
  `table` or `plain` for human review. See [review the render plan](references/review-render-plan.md).
- `--quiet` - use when only the published destination should be printed.
- Source mapping - with the `cratis` target, build errors and debugger locations in inline `.play`
  bodies point at the authored `.play` line when the model folder and destination are known. Keep the
  model and output in the same relative layout when building elsewhere.
- Diagnostics - distinguish compiler (`PLAY*`), execution plan (`PLAN-*`), renderer (`STAGE-*`),
  and CLI (`CLI-RENDER-*`) findings; see [review the render plan](references/review-render-plan.md).

| Exit | Meaning |
| --- | --- |
| `0` | Published, or with `--check` already current |
| `1` | Input missing or contains no `.play` documents |
| `5` | Planning failed, publication refused, or recovery pending |
| `6` | With `--check`: writes, deletions or a manifest rewrite pending |
| `9` | With `--strict`: acceptance failed |
| `10` | Unexpected failure |

Precedence: errors (`1`, `5`, `10`) over `9` over `6` over `0`.

### Related commands

- `cratis screenplay validate <PATH> --executable --target cratis [--name <NAME>]` - in-memory target
  admission of the whole application, nothing written; target errors exit `5`.
- `cratis screenplay baseline check <PATH>` - the CI gate for admitted event revisions; render's
  baseline warnings do not replace it.
- `cratis run` - boot the model in a disposable sandbox (`cratis-stage-run-sandbox`).

### Programmatic planning

Use the CLI unless you own a planner integration. Programmatic planning is C#-only; see
Programmatic planning in your language reference.

- `PlanFrom` - plan selected source scopes, without scaffold, from sources or an already loaded model.
- `PlanScaffold`, `PlanRepository` - plan application scaffold or shared multi-service repository files separately.
- `CreateProfile`, `Plan`, `CheckPublication` - resolve immutable target inputs, plan from a compiled model, then check the actual destination before publishing.
- Profile inputs - carry Scene, packages, locales, attachments, realization, assets, source mapping and reducer settings.
- Source-plan options - preserve identity, placement and scaffold profile; compose shared UI only over installed proxies.
- Strict and gap policies - enforce acceptance; never treat a gap option as permission to omit behavior.

### Renderer conformance tests

Testing your own renderer's round trip? Gate it on the semantic loss ledger in the renderer
repository's non-packable specification project, referencing the source adapter's published
package; read [semantic conformance](references/semantic-conformance.md).

## Where hand-written code goes

Everything hand-written for a rendered application goes in `Customizations/` at the application root.
Add only what you need. The renderer never reads or writes this folder, so it cannot report a broken
customization; mistakes show at build or run time.

| Seam | For |
| --- | --- |
| Host hooks | Service registrations, options, extra endpoints and middleware |
| Your own types | Adapters and services, in your own namespace |
| Dependency import | Project and package references, build properties |
| `Customizations/styles.css` | Font and `--cratis-*` design-token overrides |

The file names, hook signatures and shapes are in your language reference (Host hooks, Your own types,
Dependencies, Styles). Rules for every seam:

- The services hook runs after the generated registrations and before the host is built; the last
  registration of a service wins, so register your own abstractions and replace a generated one only
  on purpose. The application hook runs last, after the generated middleware and endpoints, so it
  cannot place middleware before them. An unimplemented hook costs nothing.
- Keep your types out of namespaces the renderer generates; a type there can shadow a generated
  reference.
- Endpoints you add are anonymous unless you secure them; modeled authorization covers only rendered
  artifacts, while application-wide sign-in, once configured, covers every route except the health
  check. Put them on a path no generated route uses.
- Supply adapter configuration through the environment or a secret store, not the scaffold settings
  file, which an application-scope render can overwrite. Keep secrets out of `Customizations/`.
- Named sinks, the generated runtime files for modeled sign-in and onboarding, and signed forwarded
  identity each need deployment settings: see Configuration in the language reference.
- Forwarded identity trust is off unless enabled explicitly or automatically by rendering a supported
  modeled identity provider for AuthProxy. In both cases the backend must not be directly reachable:
  require a trusted proxy on every request to strip caller-supplied identity headers and set its own.
- Registering a service does not replace a throwing stub or make a refused construct renderable. If a
  gap has no callable seam, stop and agree a model attachment or a separately owned implementation.
  Never add a second handler for a generated route.

## Report

Report the application name, target, model revision, destination, scope, the check result before and
after publication, the gaps with their owners, and the target checks run. Report a model specification
run separately from tests of the rendered application.

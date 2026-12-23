# Review a render plan before publishing

## Contents

- Check and review
- Ownership and recovery
- Account for incomplete output
- Model shapes worth checking
- Reconcile the slice and prove UI parity
- Approve a custom UI package set

## Check and review

Check against the **real** destination. An empty temporary folder cannot tell you about an existing
manifest, a stale file someone edited, or another tool's file at the same path. Record the application
identity, target, model revision, destination and scope. A project name is not the application
identity. Keep persisted identities and the destination's ownership files on every re-render.

Decide from the `--check` exit code, not from files another run left in a folder:

| Exit | Decision |
| --- | --- |
| `0` | The destination is current. Run the behaviour checks; convergence is not runtime proof. |
| `6` | Writes, removals or a manifest-only rewrite are pending. Inspect each change before publishing; ask only for removals, hand-edited overwrites or out-of-scope writes. |
| `5` | Planning or publication was refused, or recovery is pending. Keep the diagnostic; a fresh render does not fix ownership. |
| `9` with `--strict` | Acceptance is incomplete. A check wrote nothing; a real render has already published the safe files, so inspect the destination instead of assuming a rollback. |
| `10` | Unexpected failure. Inspect the cause, the manifest and any recovery state before trying again. |

With `--output json`, read every `changes` entry: `kind` says whether a path is written, removed,
unchanged or refused, and `sources` names the model elements behind it. For a scoped check, also read
`outsideScope` and `orphaned`.

For automation, the receipt includes before/after file and manifest hashes, the `bySource` index,
and whether recovery occurred (`recovered`). A check also includes counts, refusal reasons and
`recoveryPending`.

Separate `PLAY*` compiler errors, `PLAN-*` execution issues, `STAGE-*` target findings and
`CLI-RENDER-*` CLI findings. Unknown target is `CLI-RENDER-001`; renderer contract violation or
unusable doc comments can produce `005`; documents rendered without doc comments warn with `006`.
Unexpected planning failure (`027`, exit `10`) belongs in a Stage bug report.

One check collects every independent refusal it can reach, each listed once, rather than stopping at
the first. Classify the whole list before editing anything: several refusals often share one cause,
and a per-refusal fix can undo another. Then check again, because a check that depended on a refused
construct was skipped and can report once that construct is admitted. Two refusals are
the exception and stop the plan before the other checks run, so fix them first: a target-profile
mismatch (`STAGE-CRATIS-001`), then an executable model version the renderer does not admit.

## Ownership and recovery

- **Managed slices:** the manifest records generated command, event, view, reaction, specification
  and screen artifacts with hashes. Never edit them.
- **Scaffold:** host, project/build files, settings, README and frontend shell. Prefer customization
  seams; make necessary edits such as a frontend dependency only with a preservation plan. Later
  scoped renders leave scaffold alone; a full render plans it again and can overwrite approved edits.
  Save the adjustment outside the managed copy and check drift before approving a full re-render.
- **Application-owned files:** `Customizations/` is never planned (`STAGE-CRATIS-005` for a colliding
  model); other unmanaged files are never overwritten. Keep `.cratis/stage/rendering.json` intact.
- **Publication state:** `.cratis-render/` holds the journal, staged bytes and backups, not source to
  edit or commit. Publication writes the manifest last. The next real render recovers an interrupted
  publication first, completing it or restoring prior bytes exactly. Stale files are removed only
  while their bytes still match the manifest.

Overwriting an edited managed file needs specific approval before `--force`. `--force` never takes
over an unmanaged file, deletes an edited stale file, or changes a stored event type id. A check is
read-only: it cannot recover an interrupted publication. Keep the destination as it is and review the
recovery before an approved real render.

## Account for incomplete output

- **Excluded slices (Cratis):** a default render skips each slice or specification that Screenplay
  binding refuses, with its dependants, and still exits `0`: one `CLI-RENDER-037` warning per
  exclusion, a `CLI-RENDER-038` summary (`Excluded 1 of 3 slices`), an `UNSUPPORTED.md` entry and
  `ScreenplayExclusions.g.cs`. While any exclusion remains, publication deletes no stale file.
  `--strict` refuses instead (`5`, original Screenplay codes); a `--scope` naming an excluded unit
  gives `CLI-RENDER-039`.
- **Omitted specs (Cratis):** an unsupported scenario can appear in refusals with no generated
  test; `STAGE-PLAN-007` summarizes ordinary specification omissions. `STAGE-ESM-024` on a view
  specification that uses `given clock` is such an omission in an older Stage. A current one gives it
  only for a clock finer than a millisecond, or with `when append` or `when redelivered`. It is listed as an error when
  something else refuses the plan; fix the other diagnostics and keep the clock. Review the original scenarios
  against generated executable tests, even in strict mode.
- **Omitted owners (Cratis):** for eligible unsupported event members a non-strict plan may omit
  the event and dependent owners. Review `STAGE-DEGRADE-001` (root) and `STAGE-DEGRADE-005`
  (dependents), and the completeness and unsupported reports. Report placeholders describe
  missing code; they are not executable stubs. Strict mode refuses planning instead.
- **Throwing performer (Cratis):** `STAGE-IMPL-006` and `STAGE-NOT-RUNNABLE.md` identify unverified
  query bodies; the endpoint exists but throws on invocation. Supply a supported implementation
  attachment or arrange a separately owned implementation; DI registration alone does not fix it.
- **Throwing command handler (Cratis):** `STAGE-DEGRADE-002` means a handler is only described with
  `implementation` hints; `STAGE-DEGRADE-003` means its body is in a language other than C#. The plan
  is `Degraded`: the command renders, but its handler throws before returning any events. Add a
  `csharp` body. Strict mode refuses the plan instead, and so does a selected reaction that invokes
  the command.
- **Unsupported or disabled (Axon):** inspect `UNSUPPORTED.md` when emitted, and compare disabled
  JUnit tests with the modeled scenarios. Do not treat a skipped test as delivered behavior.

## Model shapes worth checking

If validation succeeds but rendering refuses, keep the exact diagnostic and reproduce the shape on
the renderer bundled with the CLI:

- A case table substitutes each row's values for `case.<parameter>` and expands to one generated
  class per named case (`<Spec>_<Case>`; file `when_<spec>_<case>.cs`). Give cases names that stay
  distinct after identifier normalization. `STAGE-CRATIS-004` refuses collisions rather than silently
  overwriting a test. Review every case, not just the specification template.
- One event trigger can produce events and invoke commands, including acknowledge-only refusal
  handling. Direct events append before commands, preserving each list's order. Unhandled refusal
  stops later commands; already accepted events are not rolled back. Delivery-based keys deduplicate
  the direct appends on redelivery. Returned commands have no such keys: a redelivery runs every one
  again, including those that already succeeded, so make each command safe to repeat. Atomic batches make
  the direct production batch atomic, not the reaction. Stage refuses direct productions with event-producing
  refusal branches (rerun commands can append their events twice), and mixed productions and invocations across
  separate triggers on the same event in one reaction (ordering would change), with `STAGE-ESM-037`.
  Attached C# bodies are separate: return only a determinable events-only or commands-only effect
  (or no effect); mixed or undeterminable results are refused with the same code.
- A `from` mapping may restate the resolved scalar identity only with a direct `set` of the same
  key property from the same event source, event property path or literal. Different values or
  operations, writes in `every` or joins, and restatements of composite parts are not equivalent.
- A read model with several key parts renders a `<ReadModel>Key` record and an `Id` property of that
  type, and keeps the declared key properties. Only a scoped projection built from `from` and
  `remove with` blocks, each setting every part once from an event property, can build it. Refused:
  reducers and flat projections; `every`, joins, children or nested blocks; optional, collection,
  date-time or decimal parts, or parts that are not primitives or concepts; a mapping that also sets a
  part; a property already named `Id`; protected live queries over the read model; and single-instance
  queries by key parts. Do not replace a domain key with a lossy string to pass admission; implement
  that read model by hand instead.
- A policy that compares a claim with `subject` or with a property of the authorized command or query
  can match only when that value is text, a UUID, a date or a date-time. A whole-number, decimal or
  Boolean target renders, but the comparison never matches, so the gate denies every caller (and under
  `not` it still never allows). Any other target, such as a collection or another type, is refused with
  `STAGE-ESM-015`. Carry the compared value as text or a UUID.
- `STAGE-IMPL-002` is a command handler without a usable C# body that a reaction invokes, or whose
  requirement is missing or inconsistent. A `cratis` version with an older renderer also reports it for
  every described handler. No engine can run such a handler; attach a C# body in the model or implement
  it by hand. The sandbox and the specification executor also report it for a `may produce` handler,
  which the renderer does accept.
- `STAGE-SCREEN-008` is a form whose command name matches more than one command. The message lists the
  candidates; name the intended command unambiguously in the model. A `typeName` or `route` on the form
  does not resolve it.

## Reconcile the slice and prove UI parity

Reconcile the **whole slice**, even for a delta delivery. Map each modeled contract (including
identity, policies, negative paths and observable effects) to its actual generated or owned
implementation. Map each generated/owned behavior back to a contract. Map each contracted
scenario, including expanded cases, to a native executable spec and verify what it asserts.
Record both directions' unmatched items and every skipped, omitted or stubbed scenario, with an
owner and the check that would close it. Report sandbox/model results separately.

For UI, account for each modeled screen, layout, template, component, action, binding, theme and
localized string the slice uses. Check the generated Scene and bindings against the model, including
which scopes' proxies are present. Then run the application and exercise the modeled interaction
paths in a browser with the applicable persona and data. Keep browser evidence of visible outcomes,
including the modeled refusal/empty states where applicable; a successful frontend build or emitted
Scene is not fidelity. Report unproved or missing artifacts as gaps.

Keep modeled outcomes, hand-written implementation and runtime proof separate. For a foreign inbox or
outbound event, inspect the generated artifact; admission of one capture does not prove nested or
child mappings in another. Exercise the adapter that supplies observations, not just the parser.

When the model binds but the renderer refuses a required behaviour, separate that refusal from a
collision in the destination. Keep the business requirement in the model and record which behaviour is
realized by hand. Choose a seam with an owner, a target test and a re-render check; never patch a
managed file as a standing solution. If the next render would claim that file, or there is no safe
seam, stop. After publication, rerun the identical check and test the outcome on the real target. List
the scaffold work still owed by the application owner.

## Approve a custom UI package set

Use a JSON object with `version: 1` (the document schema) and a `packages` array. Each entry contains:

- `manifest`: the Scene package manifest, with `name`, `version`, and its `kind` (`ComponentLibrary`,
  `Styling`, or `Blueprint`). Supply its contributions in `components`, `layouts`, `screenTemplates`,
  `dialogTemplates`, `themes`, `assets`, `runtimeSingletons` and `designSystems` as applicable.
  `dependencies` entries have `name` and `versionRange`. An optional manifest `module` must equal
  `module.npm`. Omit unknown fields; the reader rejects them.
- `module`: `npm` (npm package name), `version` (version or range), `export` (the runtime bundle's
  named export), and optional `styles` (paths inside that same npm package, never URLs).

Approve only packages you intend the generated frontend to install and import. Do not reuse a
shipped or already approved manifest name. Icon libraries cannot be supplied this way. Unapproved
packages (`CLI-RENDER-007`), unknown layouts (`008`), incompatible packages (`009`), unknown themes
(`010`), unusable root templates (`019`) and missing blueprint templates (`020`) block the render.

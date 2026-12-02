# Read the acceptance evidence

How to read each report the default path produces. Each one proves only what it says.

## Declared gate

A `screenplay.json` at the model root declares the default gate for both CLIs:

- `validation.checks` — completeness check names, codes or `all` (one item each; comma-separated items are invalid). `all` grows as the tool adds checks; an explicit list pins membership.
- `validation.warningsAsErrors` — `true` makes warnings fail. Omitting the flag on the command line does not turn it off.
- `validation.scope` — default reported scope.
- `validation.openQuestions` — `report` or `fail`.
- Precedence: each explicit option replaces only its own setting, and any `--check` replaces the file's list. An invalid or unreadable file refuses with exit `2`; it is never treated as missing. People author this file; no tool writes it.

## Specification report

`screenplay test --format json` has `sourceRevision`, `outcome`, `discovered`, `selected`, `executed`, `passed`, `failed`, `unsupported`, `diagnostics`, `planIssues` and `results`. Each result has `address`, `semanticId`, `outcome`, `executionOutcome`, `failures`, and nullable `capability` and `reason`. `executed` excludes unsupported scenarios. `planIssues` lists capability issues even when the selected specifications pass. `sourceRevision` identifies the document bytes only, not identities, notes, the gate or the release baseline.

| Exit | Meaning |
| --- | --- |
| `0` | Every selected specification passed |
| `1` | At least one failed, even if others were unsupported |
| `2` | Invalid arguments, selection or input |
| `3` | The model did not bind (`unbound`, with binding diagnostics and no results), or nothing failed but some execution was unsupported |

## Diff

`screenplay diff --format json` has `before` and `after` (`path`, `sourceRevision`, `persistedIdentities` — whether that input supplied a persisted identity catalog, not whether it was used for matching — and `modelRevision`, `null` when that side has no compiled model) and `difference`:

- `matching`: `identity` when both inputs are folders holding persisted identities for the same application; a declaration that keeps its semantic ID is then recognized as the same declaration rather than a removal plus an addition, though a rename combined with a move to another document can still produce separate `renamed` and `moved` entries. `address` when either input lacks persisted identities, even if the other has them and even across applications; a `.play` file input never has them. A renamed or moved declaration is then not recognized as the same declaration: it usually reads as a removal plus an addition, and if another declaration now holds its old address, the two are compared as one. Two identity folders from different applications do not compare (exit `2`). Confirm continuity with the owner before calling a removal and addition a rename.
- `complete` and `hasSemanticChange`: `true` means a known change exists. `false` is possible only for a complete comparison. `null` means coverage is incomplete. Address matching is always incomplete, even for identical sources, so read the change lists instead of trusting the verdict.
- `beforeExecutable` and `afterExecutable`: whether each side binds. With address matching, if either side does not bind, both sides compare by authoring declaration keys only, without property-level matching, and `sections` reports the gap. Identity matching is not reduced this way.
- `declarations`: added, removed, renamed and moved declarations.
- `members`: changed authored members. Structured members, including validation rules, compare member by member and report `changed`. Only inline code, bodies, content and file references compare by hash and report `opaqueChanged`.
- `events`: property added, removed or retyped, and generation added or removed. `contractBreaking` stays visible even when `generationCovered` is true.
- `enumerations`: changes to the stored numbers of enum members.
- `specifications`: added or removed specifications and changed expected outcomes.
- `dependants`, `identities` and `slices`: direct dependants, identity changes, and changes grouped by slice with their dependent slices.
- `agentExposure`: operations `added` to or `removed` from the agent allowlist, and `scopeChanged` (widened or narrowed) or `descriptionChanged` entries. It has its own `complete` and `hasExposureChange`; the structural verdict ignores it, and a side that fails to compile makes it unknown (`null`), not empty.
- `sections` and `notCompared`: what the comparison could not cover. Read them before concluding.

`diff` exits `0` when it compared and `2` when it could not run, including identity folders from different applications. A change never sets a non-zero exit.

## Release baseline

`screenplay baseline check <ROOT>`: exit `0` means every admitted revision matches. `1` means `BaselinedRevisionChanged` (with the first differing path) or `BaselinedRevisionMissing`. `2` means it could not check, for example missing identities (`PersistedIdentitiesRequired`), an unreadable baseline or a model that does not bind. A missing baseline passes with nothing compared and is distinct from an unreadable one. A malformed baseline is never treated as absent or repaired automatically.

## Target admission

`cratis screenplay validate <ROOT> --executable --target cratis -o json` reports `binding.executable` and `targetAdmission` with `status` (`passed`, `failed` or `skipped`), `diagnostics`, `refusals` (each with `artifact`, `kind` and `codes`) and `implementationGaps` (requirements a person must still implement). The exit code comes from diagnostics only, so exit `0` can still carry refusals and implementation gaps. List every refusal and gap in the review. `skipped` means admission did not run: the model did not bind or `--no-render-admission` was set.

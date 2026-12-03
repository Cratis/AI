# Migration profiles

A migration profile carries the guidance for moving an application across one major version of one product. It is installed on demand for the length of the upgrade and removed afterwards. The rest of the corpus teaches only the latest release and names no versions. A migration profile is the one place where text names the versions it moves between.

## Naming and metadata

A migration profile has the id `cratis/migrate/<product>-<from>-to-<to>`, for example `cratis/migrate/arc-24-to-25`. Its catalog entry in `publicProfiles` has:

| Field | Value |
| --- | --- |
| `composes` | `[]` |
| `availableTargets` | exactly one skill, `cratis-migrate-<product>-<from>-to-<to>` |
| `languages` | the languages the guidance covers |
| `description` | one sentence that says the profile is temporary |
| `migration` | `product`, `from` and `to`, equal to the parts of the id, plus optional `packages` (NuGet and npm package names that identify the product) as a hint for the planned detection |

`to` is greater than `from`. A profile may span a major that the product skipped.

## How it is kept out of the default corpus

- No profile composes a migration profile, and a migration profile composes nothing, so no selection reaches it implicitly.
- It is not `featured`, so `cratis ai profiles list` hides it unless `--all` is given.
- Only migration profiles target a `cratis-migrate-*` skill.
- The Pi package loads no migration skill for a repository without `.cratis/ai.json`. It loads one only when the configuration selects its profile.
- The Claude, Cursor, Codex and GitHub plugins expose every skill in the corpus and apply no profile. They expose a migration skill too. Its description is narrow so that it is chosen only for its own upgrade.

`yarn workspace @cratis/ai-verification run verify` enforces the shape. It also allows Cratis package versions in a `cratis-migrate-*` skill and nowhere else. Source citations and checkout-only paths stay forbidden there.

## Install and remove

Install it next to the current selection:

```bash
cratis ai install --profiles cratis/application,cratis/migrate/arc-24-to-25 --harnesses pi --languages csharp
```

Remove it by running the command again without the migration profile:

```bash
cratis ai install --profiles cratis/application --harnesses pi --languages csharp
```

Use the profiles, harnesses and languages the repository already selects. `cratis ai profiles list --all` shows migration profiles. Today the full selection must be restated to add or remove a profile.

## Skill shape

A migration skill follows `cratis-ai-corpus-authoring` and uses these sections in order:

1. What changed: symptom, cause and who is affected.
2. Inventory before the change.
3. Order of the steps, each ending in something checkable.
4. Verify: restore and build, specs, and the check the product needs (a document diff for HTTP APIs; replay or redaction checks when events or projections change, or a statement that none is needed).
5. Finish: reinstall without the profile.

Every claim is checked against the latest release of the product and the published migration notes of the dependencies involved. The evidence is kept in review notes, not in the skill.

## Ownership, scope and retirement

- **Ownership.** The product team that ships a major, or removes an obsolete API, writes the matching migration profile in the same release window. Corpus maintainers review it. It is an item on the product release checklist.
- **One hop per profile.** Hops are shipped one major at a time, newest first. An application that crosses several majors installs every hop and applies them in ascending order.
- **Retirement.** Once the CLI tolerates retired profile ids, a profile stays until the product's second major after its `to` version. Until then no profile is retired.
- **Non-major changes.** A drastic change that is not a major may also get a migration profile. The id scheme for it will be designed when the first one is needed.

## Where migration skills live

For now migration skills stay in the normal skills folder. Plugin users can see them, so each description must be narrow. They move to a separate folder once the CLI supports it.

## Planned CLI support

Not available yet. Planned: `cratis ai migrations list`, `cratis ai migrations add <id>` and `cratis ai migrations remove <id>`, and a one-line hint in `cratis ai status` and `cratis ai update` when a package is below a profile's target major. A migration profile is never installed automatically. Until then, use `cratis ai install` with or without the profile, as described above.

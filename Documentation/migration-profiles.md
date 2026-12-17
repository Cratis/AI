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
| `migration` | `product`, `from` and `to`, equal to the parts of the id, plus optional `packages` (NuGet and npm package names that identify the product) that `cratis ai migrations list` uses to mark the profile relevant |

`to` is greater than `from`. A profile may span a major that the product skipped.

## How it is kept out of the default corpus

- No profile composes a migration profile, and a migration profile composes nothing, so no selection reaches it implicitly.
- It is not `featured`, so `cratis ai profiles list` hides it unless `--all` is given.
- Only migration profiles target a `cratis-migrate-*` skill.
- The Pi package loads no migration skill for a repository without `.cratis/ai.json`. It loads one only when the configuration selects its profile.
- The Claude, Cursor, Codex and GitHub plugins expose every skill in the corpus and apply no profile. They expose a migration skill too. Its description is narrow so that it is chosen only for its own upgrade.

`yarn workspace @cratis/ai-verification run verify` enforces the shape. It also allows Cratis package versions in a `cratis-migrate-*` skill and nowhere else. Source citations and checkout-only paths stay forbidden there.

## Install and remove

With Cratis CLI v3.167.0 or later, in a repository that already has `.cratis/ai.json`:

```bash
cratis ai migrations list
cratis ai migrations add cratis/migrate/arc-24-to-25
cratis ai migrations remove cratis/migrate/arc-24-to-25
```

`list` shows the corpus's migration profiles and marks one relevant when the project declares a matching package at the starting major. `add` and `remove` keep the saved harnesses, languages and other profiles, resynchronize the corpus and accept `--dry-run`; `remove --all` drops every migration profile. `cratis ai status` and `cratis ai update` print a one-line hint when a relevant profile exists. A migration profile is never installed automatically.

Alternatively, restate the full selection with `cratis ai install`, with or without the migration profile:

```bash
cratis ai install --profiles cratis/application,cratis/migrate/arc-24-to-25 --harnesses pi --languages csharp
cratis ai install --profiles cratis/application --harnesses pi --languages csharp
```

Use the profiles, harnesses and languages the repository already selects. `cratis ai profiles list --all` also shows migration profiles.

## Skill shape

A migration skill follows `cratis-ai-corpus-authoring` and uses these sections in order:

1. What changed: symptom, cause and who is affected.
2. Inventory before the change.
3. Order of the steps, each ending in something checkable.
4. Verify: restore and build, specs, and the check the product needs (a document diff for HTTP APIs; replay or redaction checks when events or projections change, or a statement that none is needed).
5. Finish: remove the profile (`cratis ai migrations remove`).

Every claim is checked against the latest release of the product and the published migration notes of the dependencies involved. The evidence is kept in review notes, not in the skill.

## Ownership, scope and retirement

- **Ownership.** The product team that ships a major, or removes an obsolete API, writes the matching migration profile in the same release window. Corpus maintainers review it. It is an item on the product release checklist.
- **One hop per profile.** Hops are shipped one major at a time, newest first. An application that crosses several majors installs every hop and applies them in ascending order.
- **Retirement.** A profile stays until the product's second major after its `to` version. The CLI drops a retired profile id from a saved selection with a warning.
- **Non-major changes.** A drastic change that is not a major may also get a migration profile. The id scheme for it will be designed when the first one is needed.

## Where migration skills live

For now migration skills stay in the normal skills folder. Plugin users can see them, so each description must be narrow. They move to a separate folder once the CLI supports it.

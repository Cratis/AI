---
name: cratis-ai-corpus-authoring
description: Use when adding, changing, reviewing or retiring a skill, reference, rule, agent, prompt, install profile or evaluation case in the Cratis AI corpus. Not for product or repository documentation (use cratis-engineering-docs-authoring), and not for choosing which profiles a consumer repository installs (the profiles rule covers that).
license: LICENSE
---

# Maintain the Cratis AI corpus

## Contents

- How the corpus reaches an agent
- Default path
- Capability catalog
  - Corpus pieces
  - Skill content
  - Skill frontmatter
  - Rule frontmatter
  - Agent frontmatter
  - Profile entries
  - MCP tools and scripts
  - Checks
- Review a corpus piece

The Cratis AI corpus is the canonical `.cratis/ai/` tree in the corpus repository: `skills/`, `rules/`, `agents/`, `prompts/`, `hooks/`, `profile-catalog.json`, `manifest.json`, `mcp-servers.json` and generated `harnesses/<harness>/` adapters. Edit only these canonical sources, never an installed copy or a generated adapter, because the next install or regeneration overwrites them. Read the `authoring-skills`, `profiles` and `ai-distribution` rules before changing anything. Hook implementation and MCP server descriptors are outside this skill; check their wiring when a corpus change affects them.

## How the corpus reaches an agent

Two channels install a profile selection, and they select differently, so check every change in both:

- **`cratis ai` CLI** (`install`, `update`, `status`, `uninstall`): copies the selection into the consumer's `.cratis/ai/`, records the selection in `.cratis/ai.json` and owned files in `.cratis/ai.manifest.json`, and links each selected harness (Claude, Codex, Copilot, Cursor, OpenCode, Pi) to that copy.
- **`@cratis/pi` package** (standalone Pi): reads the consumer's `.cratis/ai.json` and serves skills and rules from the corpus packed inside it, which holds only skills some profile lists. It steps aside when `.cratis/ai.manifest.json` exists, and exposes every catalog skill when there is no `.cratis/ai.json`.

The plugin marketplace entries (Claude, Codex, Copilot, Cursor) also expose the whole `skills/` directory, with no profile or language filter.

Both channels include every profile named in the selection, plus each profile it composes that lists a selected language, lists `language-agnostic`, has no `languages`, or when no languages are selected. The installed skills are the union of the included profiles' `availableTargets`; linking to a skill never installs it. `rules/general.md` always loads.

| Behavior | CLI | Pi package |
|---|---|---|
| `references/<language>.md` and `references/<language>-<topic>.md` | Installed only for selected languages (all when none are selected); `react` also selects TypeScript | Whole skill directories ship |
| Rule with `profile: cratis/<id>` | Needs that ID or a descendant named directly in the selection; composition does not count | Matches the composed selection |
| Rule whose globs all name one language's files | Installed only when that language is selected, so an install naming no languages gets none | Kept when no languages are configured |
| Path-scoped rules | Installed as files each harness loads by path (Copilot through generated instructions) | Only universal rules enter the system prompt; scoped rules attach when a matching file is touched |
| Agents, prompts, hooks | Installed for every profile and linked into each selected harness | Only its extensions load (hooks, MCP, path guidance); agents and prompts are not served |

## Default path

Start from a reader request, the corpus checkout and access to each product's released source.

1. **Scope.** Compare the request with neighboring skill descriptions. Extend the owning skill unless the trigger, default, exclusion or done-condition differs; syntax differences never justify a new skill. For a replacement or parallel rewrite, read [Large rewrites](references/large-rewrites.md) first. Done when one sentence each names the request, the nearest miss and the observable success.
2. **Pin the release.** For each product and SDK the piece teaches, find the latest stable published release and the tag it was built from; the highest-sorting tag can be stale or an older ancestor. Read signatures at that tag with `git grep <symbol> <tag>` and `git show <tag>:<path>`, never in a working tree. Done when every claim you will write has tag-level evidence in your notes; stop on any disputed claim until it is reconciled.
3. **Inventory.** List every public operation, attribute, option, mode, configuration key, diagnostic and failure behavior of that release, separately per SDK, with the inventory table in [Skill anatomy](references/skill-anatomy.md); compare with samples and the previous corpus. Done when each row has a teaching destination or a verified boundary. Silence in one SDK is not evidence of a gap.
4. **Write `SKILL.md`.** Language-neutral, even when one SDK implements the task: what the mechanism is, when to use it instead of the alternatives, the runtime behavior a consumer must know, one default path, then the complete capability catalog (see Skill content). Done when a reader holding only this file can choose the right operation and knows which reference to open.
5. **Write native references.** Give each supported SDK `references/<language>.md` (Java separate from Kotlin) with prerequisites, a minimal example, the observable result, recovery and the native form of every catalog line it supports. Done when each SDK reference covers its catalog lines and states its own gaps.
6. **Prove the examples.** Use a small, concept-fitting example with obviously illustrative names, said once; never a shared fictional world. Drop an explicit argument only after confirming omission behaves identically. Done when the cheapest parser, compiler or behavioral probe has run, with what it proved recorded in review notes.
7. **Place what loads.** Universal non-negotiables go in `general.md` (at most 4,300 bytes), file-specific invariants in narrowly scoped rules, recipes in skills and mechanical constraints in checks. Done when every new rule names its enforcement and loads only where it applies in both channels.
8. **Register.** Add the skill to `availableTargets` of every profile that owns the task, including language-specific profiles that composition would drop. Done when the CLI preview and the Pi package selection in the [pre-merge checklist](references/checklist.md) show the piece for each intended audience and not for an unrelated one.
9. **Verify and account for removals.** Regenerate adapters and run the gate in the checklist; for changed content, close the loss ledger in [Large rewrites](references/large-rewrites.md). Done when every command exits zero and no supported decision lacks a reachable destination.
10. **Evaluate and review.** Ship trigger and output cases with the change ([Evaluation](references/evaluation.md)); run models only on request, otherwise report behavior unverified. Then get a review as in Review a corpus piece. Done when the verdict has no open blockers and registration, references, cases and regenerated adapters are in one change awaiting approval.

## Capability catalog

### Corpus pieces

- **Skill** (`skills/<name>/SKILL.md`): one task a reader cannot complete with the existing skills; split only when trigger, default, exclusion or done-condition differs.
- **Neutral reference** (`references/<topic>.md`, including `react-<topic>.md`): conditional detail installed for every language; link it from the `SKILL.md` body with the condition for reading it, one level deep.
- **Language reference** (`references/<language>.md`; csharp, typescript, kotlin, java, go, elixir or python): native code for one SDK; reached only through the routing line, never linked from a neutral file, because a filtered install omits it.
- **Language topic split** (`references/<language>-<topic>.md`): when one language reference grows too long; linked only from that language's `references/<language>.md`.
- **Script** (`scripts/`): a repeatable mechanical operation; see MCP tools and scripts.
- **General rule** (`rules/general.md`): facts every session needs; keep within its byte ceiling and keep safety behavior inline rather than behind a pointer.
- **Scoped rule** (`rules/<name>.md`): a constraint that holds regardless of task, as short imperatives each with its reason, plus a backtick pointer to the teaching skill. Ship anything an analyzer, lint, hook or CI can check as that check.
- **Agent** (`agents/<name>.md`): a delegated role, only when isolation matters; keep user-authority decisions in the main session and knowledge in skills.
- **Prompt** (`prompts/<name>.prompt.md`): a workflow the user starts by name; the CLI installs it for every profile as the `<name>` command in Claude, Cursor, OpenCode and Pi and as a Copilot prompt file (Codex receives none). Give it a `description`, hand off to the owning skill and rules instead of restating them, and apply the same timelessness review.
- **Profile** (`profile-catalog.json` entry, its ID also in `manifest.json`): a selectable audience; see Profile entries.
- **Evaluation cases** (`trigger.json`, `evals.json` per skill, location in the `authoring-skills` rule): routing and output inputs that travel with every skill change.
- **Retirement**: add the old name to the verification's `retiredSkills` list, name the successor for each retained capability and move its cases.
- **Generated adapters** (`harnesses/<harness>/`, including Copilot instructions and Pi and OpenCode agents): regenerate, never hand-edit.

### Skill content

- **Description:** invocation conditions only, in the reader's words, naming the nearest sibling for near misses.
- **Main file:** what, when versus alternatives, runtime behavior, one default path, then one line per operation, attribute and option of the latest release (what it does and when to choose it), with each off-path alternative conditioned. Under 500 lines and 20,000 characters, aiming at 750 words; move detail to a linked neutral reference rather than dropping it.
- **Routing line** for SDK-specific skills, used verbatim instead of links or per-language bullets: "Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed." Refer to reference sections by name ("see Joins in your language reference"), never by link or anchor.
- **Gaps:** a capability missing from one SDK goes in that SDK's reference ("Not supported in this SDK: X. Do Y instead."). A language with no reference gets one neutral `SKILL.md` sentence with the boundary and the alternative, for example "Python has no application SDK: call the owning service through its HTTP API"; add `references/python.md` only for a verified boundary. A C#-only capability gets one short neutral note.
- **Host code:** never in `SKILL.md`; native code, imports and wiring live only in language references.
- **Long files:** above about 100 lines, open with the title, a blank line and `## Contents` listing the H2 headings exactly, in order, as plain bullets.
- **Timeless text:** no Cratis or dependency versions, package pins, "introduced in" or older behavior, except in a `cratis-migrate-*` skill, which names the versions it moves between; no source paths, line numbers, commits or issue numbers; no paths that exist only in the corpus checkout.
- **Defaults:** omit arguments whose value equals the default; show a non-default form only with the need that calls for it.
- **Links between skills:** link another skill only when every selection that installs this one also installs it; otherwise name it in backticks with its installing profile. Name rules in backticks, never by link.

### Skill frontmatter

- `name`: equals the directory; 1–64 lowercase letters, digits and single hyphens, never `anthropic` or `claude`; new skills are `cratis-<area>-<task>`.
- `description`: 1–1,024 characters, no angle-bracket tags, starting `Use when` or `Use before`, neutral voice.
- `license`: the license name or bundled license file, when the skill carries one; a vendored skill keeps its upstream license and notice.
- `compatibility`: 1–500 characters of environment requirements, only when the skill needs a specific environment.
- `metadata`: vendor-specific values, as strings.
- `metadata.cratis-hint-paths`: for a skill tied to a file area; one double-quoted line of space-separated globs. After a write or edit to a matching file, Pi's path guidance tells the agent to read the skill unless it is already in context; only Pi uses it.
- `allowed-tools`: tools the skill may use without asking, where the harness honors it.

### Rule frontmatter

- `applyTo`: the file globs, as one comma-separated plain glob string; generated Copilot instructions use it.
- `paths`: the same globs as a YAML list, for harnesses that load rules by path.
- `profile`: `application` (any selected `cratis/application` profile), `framework` (any selected `cratis/engineering` profile) or `cratis/<id>` (see the channel table); omit to install for every profile.
- **Language and documentation scope:** globs that all name one language's extensions make the rule language-scoped (see the channel table); the CLI installs a rule whose globs name only `md`/`mdx` files only when `cratis/documentation` is selected; a rule scoped to its own file is read on demand, so never widen that glob.

### Agent frontmatter

- `name` and `description`: the role and when to delegate to it.
- `tools`: a YAML list from `Read`, `Grep`, `Glob`, `Bash`, `Edit`, `Write` and `Agent`, granting exactly the promised work; generation fails on any other name.
- `readonly: true`: for review-only roles; generation fails when such an agent also lists `Edit` or `Write`.
- `modelTier`: `scoped`, `strongest` or `reviewer`, which each consumer binds to a model; reviewers use `reviewer`. Never write a native `model`, which fails generation because model IDs are not portable.
- `reviewIndependence: different-provider`: on a reviewer whose verdict must come from a provider family other than the writer's; when the harness cannot honor it, the review report states `single-provider`.
- **Body:** inputs, permitted reads and writes, handoffs, stop conditions and a verifiable return contract, plus a safe fallback or stop when a named skill, rule or tool is not installed, because agents install for every profile.

### Profile entries

- `id`: the `cratis/...` identifier, also listed in `manifest.json`; take existing IDs from `cratis ai profiles list`.
- `availableTargets`: the skills the profile installs.
- `composes`: profile IDs included with it, subject to their `languages`.
- `languages`: the languages a composed profile requires; omit for no filter rather than writing `[]`, which the CLI and the Pi package interpret differently. `language-agnostic` always composes.
- `description` and `featured`: shown by `cratis ai profiles list`; featured profiles are offered first in an interactive install.
- Sections: `publicProfiles` for applications built on Cratis, `engineeringProfiles` for Cratis repositories.

### MCP tools and scripts

- **MCP tools:** name the server once, then its protocol tool (the `screenplay` server's `propose-ast` tool), never a harness-prefixed name. Tell the reader to resolve the invocation name from the connected client's tool listing, and for a server the corpus does not register, the user's configured alias, because prefixes differ per harness and a fixed one can address the wrong server.
- **Scripts:** say whether to execute or read the script, with prerequisites, inputs, known errors and the pass signal. Handle known errors inside the script and preserve the wrapped command's exit status, because apparent success after an unperformed check is not verification.

### Checks

- **CLI preview:** `cratis ai install --dry-run` against the checkout, with harness, profile and language options, before trusting a selection; commands are in the checklist.
- **Install conformance:** `cratis ai test --install-only` runs the install fixtures without a model; pin an important selection in a fixture.
- **Pi package selection:** the Pi package specs in the adapters test subset; add a case for a selection that matters.
- **Static gate:** regenerate adapters, run adapter checks, corpus verification, the corpus test subset and `git diff --check`, all exiting zero.
- **Behavior:** trigger and output evaluations, run only on request, with results kept untracked.

## Review a corpus piece

Review read-only: never edit during a review; attach a proposed edit to each finding. Check routing against neighboring descriptions, the workflow and every catalog line against the owning product's latest release, placement (neutral main file, native references, gaps), reachability in both channels, evaluation inputs and the [pre-merge checklist](references/checklist.md). Then attempt the task from the installed result alone, without checkout context. Write the report as the `review-reports` rule defines (Blockers, Suggestions, Dismissed, Verdict, and a Not examined line naming every evaluation run, install or check not performed). Prefer a reviewer from a different provider family than the writer's; when a reviewer hits quota or context limits, keep its findings and hand the unchecked remainder to a fresh reviewer.

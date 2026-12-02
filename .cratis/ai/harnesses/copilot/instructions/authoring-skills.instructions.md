---
applyTo: ".cratis/ai/skills/**,.cratis/ai/rules/**,.cratis/ai/agents/**,.cratis/ai/prompts/**"
paths:
  - ".cratis/ai/skills/**"
  - ".cratis/ai/rules/**"
  - ".cratis/ai/agents/**"
  - ".cratis/ai/prompts/**"
profile: framework
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Authoring skills and rules

A skill teaches one task; add one only when a reader cannot complete a task with the existing skills, not to document a product area. A vendored third-party skill keeps its upstream text, license and notice, changed only to keep links and packaging valid.

## Name and description

- Make the directory equal `name`: 1–64 lowercase letters, digits and single hyphens, never `anthropic` or `claude`; name a new skill `cratis-<area>-<task>`.
- Use only the frontmatter fields `name`, `description`, `license`, `compatibility`, `metadata` and `allowed-tools`, with vendor-specific values as strings under `metadata`.
- Start the description with `Use when` or `Use before`, state the task and situation in the reader's words, then name the nearest skill to use instead. Keep it to invocation conditions in neutral voice (no `I`, `you`, `your`), because descriptions load as instructions.

## Body

- Give one recommended default and at most three choices in total, each with "choose this when"; point an exclusion at exactly one other skill.
- Start from stated prerequisites, give one small correct example per pattern with the output to observe and what to do when it is absent, and end every step in something checkable, because a step without a done-condition invites stopping at plausible.
- Put a reason beside every absolute so the reader can see where it stops applying.
- Delete every sentence whose removal would not change what the reader does, but never a step, condition or example that would. Write for the class of task, stripped of the originating run's repository and file names, in American English.

## Checked, timeless claims

- Check every API, flag, shape, package and default against the latest released source before writing it, and keep the evidence in review notes: no source paths, line citations, commit hashes, issue or pull-request numbers, probe results or dates.
- Teach only the latest release of every Cratis product and of every dependency, runtime and tool it uses: never name a version, the release that changed a behavior or what older releases did, and never pin a version in an install command. The only exception is a migration profile for a major-version move, installed on demand through the Cratis CLI and used only for that migration.
- Lead with the conventional pattern and omit arguments and options whose value equals the default (`[GeneratedValue]`, not `[GeneratedValue("authorId")]` on `authorId`); present a non-default form only with the need that calls for it.

## Size, references and links

- Aim for under 750 words in `SKILL.md`; verification fails a body over 500 lines or 20,000 characters. Put conditional detail in `references/`, one level deep, each named from `SKILL.md` with the condition for reading it, and open a reference over 100 lines with `## Contents`.
- Link to another skill (`../cratis-<name>/SKILL.md`) only when every selection that installs the source also installs the target; otherwise name it in backticks. Never refer to a path that exists only in the corpus repository, and refer to a rule by name in backticks with its profile, never by link.

## Tasks that several SDKs implement

- Write one skill per task, not per language. Keep a shared `SKILL.md` implementation-neutral (decision, default, outcome, when to stop, no host-language code) and say which artifact selects which reference: `*.csproj` → C#, a Node server `package.json` → TypeScript, `*.kt` → Kotlin, `*.java` → Java, `go.mod` → Go, `mix.exs` → Elixir.
- Give each SDK its own `references/<lang>.md` (Java separate from Kotlin) with prerequisite, worked example, observable result and recovery. Name every unsupported SDK with a safe alternative so no reader adapts another language's reference; add `python.md` only for a verified boundary.
- Split into a separate skill only when the trigger, default, exclusion or done-condition differs or only one implementation exists; syntax differences never justify one.

## One source of truth

- Let the skill that owns a task hold its steps; other skills and rules hand off to it, because copies diverge on the next edit. Resolve a contradiction at its source.
- Name an MCP server once, then its protocol tool (the `screenplay` server's `propose-ast` tool), never a harness-prefixed name. Put a repeatable mechanical operation in `scripts/` with its inputs, errors and pass signal, preserving the wrapped command's exit status.

## Rules

- Keep `general.md` at or under 4,300 bytes with only what every session needs. Add another rule only for a constraint that applies regardless of task, written as short imperatives, each with its reason in a clause, plus a backtick pointer to the skill that teaches the mechanism; everything teachable goes in the skill.
- Scope every other rule with `applyTo` and `paths` globs narrow enough that it loads only where it applies (a language rule only on that language's files), and a `profile` when only some repositories need it. A rule scoped to its own file is read on demand from `general.md`; never widen that glob.
- Ship a constraint an analyzer, lint, hook or CI can check as that check, with at most a one-line pointer in a rule.

## Change together, then verify

- Change a skill, its `references/`, its `profile-catalog.json` entry and its cases under `Evaluations/corpus-v2/skills/<skill>/` (three requests that should select it, three near misses naming the sibling that should win, one to three output tasks) in one change. Run model evaluations only on request, never in CI, and otherwise report behavior unverified.
- Regenerate harness adapters after changing a rule, never editing a generated adapter, then require exit 0 from `yarn workspace @cratis/harness-setup run setup`, `yarn workspace @cratis/ai-verification run verify` and `git diff --check`.

Process, evaluation and the pre-merge checklist: `cratis-ai-corpus-authoring` (in `cratis/engineering/core`).

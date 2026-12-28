<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Lane brief

## Contents

- Template
- Final gate and delivery
- Filled example
- Rules for the author

## Template

A brief is the contract between the coordinator and one lane. Write it so a
session with no other context can carry it out. Save it as
`<work-root>/<task>/brief-<lane-id>.md`.

```markdown
# Brief: <task title>, lane <lane-id>

**Valid for:** repository `<repo>`, branch `<branch>`, base `<base-sha>`,
written `<date>`. If these differ from `git`, the brief is stale: stop and
report.
**Worktree:** `<worktree-path>`. This lane is the only writer.
**Coordination:** coordinator `<coordinator>`, work root `<work-root>`
(absolute path). Overrides of the defaults: <none, or each override with its
value>.

**Goal:** <one or two sentences, the outcome and why>.

**Read first:** <rules, skills and files the lane needs, by path>.

**Owned files:** <exact paths or globs. Nothing else may change>.

**Decisions already made:** <choices the lane must not reopen>.

**Gate:** <exact repository command, or `no check — <tier>: <reason>` if the
repository requires no command for this change>.

**Authorized effects:** <beyond committing on `<branch>`: push it, open a pull
request, comment on or update the issue; or none. Merge requires a separate brief>.

**Done =**
- [ ] <observable outcome 1>
- [ ] Final gate evidence matches the clean commit (see Final gate and delivery)
- [ ] `git diff --name-status --no-renames <base-sha> HEAD --` lists only owned files
- [ ] <regenerate generated evidence, if the change affects any>

**Stop and report if:** <conditions: a rule conflicts with a decision, the
change needs a file outside the owned list, a consequential item appears>.

**Report (the `delivery` body, at most <n> characters):** files changed, checks
run with exact results, unrelated issues observed, open questions.
```

## Final gate and delivery

1. Commit all owned changes, including required generated evidence. Record the full `git rev-parse HEAD`. Require `git status --porcelain=v1 --untracked-files=all --ignore-submodules=none` to succeed with no output. Don't gate a dirty tree or let another process write to it while the gate runs.
2. Run the exact gate in the brief. Record the command and exit code; only exit zero passes. If the applicable repository tier requires no command, record `no check — <tier>: <reason>` instead, not an exit code. A failed, unavailable or unauthorized required gate is not a no-check result.
3. Repeat the same `HEAD` and status checks and confirm you are still on the brief's branch. If the branch or `HEAD` changed or the tree is dirty, report and reverify the final commit. Publish only if authorized, and send `delivery` only while that SHA still matches the lane's current clean head.

A lane delivery is not merge authorization or proof of the assembled candidate. For an authorized merge, use a separate merge brief naming the merger, target repository and branch, and the maximum queue wait; follow `cratis-orchestration-merge-gates`.

## Filled example

The repository, task, paths and gate command are illustrative. In this repository
`./eng/check-export` restores and builds the affected specs project once, then
runs its matching built specs executable and returns its result.

```markdown
# Brief: add retry limit to the export job, lane A1

**Valid for:** repository `example-org/export-service`, branch `export-retry`,
base `0123456789abcdef0123456789abcdef01234567`, written 2025-01-01.
**Worktree:** `/work/worktrees/export-retry`. This lane is the only writer.
**Coordination:** coordinator `C1`, work root
`/work/export-service/.ai-work`. Overrides of the defaults: none.

**Goal:** The export job retries forever on a failing upload. Cap it at five
attempts and surface the final failure.

**Read first:** `Source/Export/ExportJob.cs`, its specs, and the repository's
C# rules.

**Owned files:** `Source/Export/ExportJob.cs`, `Source/Export.Specs/**`.

**Decisions already made:** the cap is five and is a constant, not
configuration.

**Gate:** `./eng/check-export`.

**Authorized effects:** push `export-retry`; nothing else.

**Done =**
- [ ] A failing upload stops after five attempts and reports the error
- [ ] A spec covers the fifth failure and a success on the third attempt
- [ ] The gate exits zero with the same full `HEAD` and clean tree before and after
- [ ] `git diff --name-status --no-renames 0123456789abcdef0123456789abcdef01234567 HEAD --` lists only the owned files

**Stop and report if:** a public type must change, or another file needs edits.

**Report (the `delivery` body, at most 1,500 characters):** files changed,
checks run, unrelated issues, open questions.
```

## Rules for the author

- Copy one exact repository gate, or record the applicable no-check tier and reason; no ad hoc builds or waived gates.
- Authorized effects name every effect beyond a local commit; write `none`
  rather than leave permission implied. A lane that delivers to a coordinator
  never opens a pull request: the coordinator opens one per repository.
- Every `Done =` item is checkable by a command or a diff, not by opinion.
- Stop conditions name the escalation classes from the skill: public contract,
  breaking change, security, production data, product direction, spending.
- No credentials and no personal values in a brief.

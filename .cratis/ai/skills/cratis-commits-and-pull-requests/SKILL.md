---
name: cratis-commits-and-pull-requests
description: Use before staging changes, writing a commit message, writing or checking a pull request description, or choosing a release label. Not for preparing a platform release PR (use cratis-platform-prepare-release-pr).
license: LICENSE
compatibility: Requires Git. Checking a pull request also needs Node and an authenticated GitHub CLI (gh).
---

<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Commits and pull requests

## Contents

- What this governs
- When to use something else
- How the checks behave
- Default path
- Capability catalog
- References

## What this governs

Keep history append-only and each commit buildable and independently revertible. Rewriting can leave a commit reachable only through the reflog until garbage collection.

Treat the pull request body as consumer-facing notes and its label as release intent. Policy opt-in does not enable publication. With `cratis/release-action`, a single-PR release uses the body after stripping closed HTML comments outside code; a batch can combine bodies.

Without Cratis release policy, follow the repository's own template, labels and issue-closing process; the commit rules still apply. This workflow has no application SDK surface or language references.

Loading this skill grants no permission to commit, push, publish, merge or change issues.

## When to use something else

- Release title, intent and note for a platform release, or why a merged change is still pending: `cratis-platform-prepare-release-pr`.
- Release notes, migration guidance or announcements beyond one pull request, or repairing published notes: `cratis-release-notes`.
- Folding several finished branches into one release candidate: `cratis-engineering-release-trains`.
- Waiting for or diagnosing the CI run of a pushed head: `cratis-engineering-ci-gates`.

## How the checks behave

Check the repository's triggers and required checks. Common policy triggers are opening, editing, reopening, synchronizing, labeling, unlabeling and marking ready; some callers also run on pushes. Policy prefers live pull request metadata and falls back to the triggering event if the read fails.

| Check | Fails when | Otherwise |
| --- | --- | --- |
| Release intent, when enabled for pull requests into `main` | no release label or more than one | passes |
| Release notes, for pull requests into the default branch | the body breaks the contract with `major`, `minor` or `patch`; if the called workflow supports traces, a malformed or required-but-missing trace fails even without a version label | ordinary violations warn without a version label; `no-release` may omit a change list |
| Work records | tracked local artifacts, or the guard could not run | passes |
| Release-note drift | never | warns about mismatches with the diff or publishing workflow |

Some called policies wait briefly on an unlabeled, non-Dependabot opening into `main` with intent checking enabled. Do not rely on the grace period. Dependabot skips notes and drift and passes CI's intent check, but still gets work-record checks.

The local checker is a **partial preflight**: it checks for exactly one intent itself, runs the notes and drift programs, and treats ordinary `no-release` body warnings other than missing notes as errors. It does not run the CI intent or work-record programs, pass configured agent-author inputs, or establish any required check on GitHub.

With `cratis/release-action`, inspect the decision, then confirm the release and required artifacts for the intended commit. The main step emits intent; the post step creates the GitHub release, and the caller publishes artifacts. Neither a decision nor a green policy run proves publication or issue closure:

| Outcome | Meaning |
| --- | --- |
| `release` | Proceed with a stable release |
| `prerelease` | Proceed with prerelease publication; a PR prerelease has no GitHub release |
| `no-release` | Deliberately skip publication |
| `no-label` | No applicable release intent; investigate if a release was expected |
| `error` | No publication decision, for example conflicting intent or a version calculation failure; the caller may fail the run on this reason |
| `dependabot` | Skip a Dependabot change |
| `not-merged` | Skip a pull request closed without merging |
| `no-pull-request` | No merged pull request for the commit in single-PR mode |
| `already-released` | A release already exists for this commit; check artifact delivery separately |
| `batched` | Wait for the window, or a pending `major` is holding a hotfix batch |
| `nothing-pending` | No eligible changes to release in the range |
| `no-prerelease-version` | No version for the open pull request |
| `placeholder-version` | Manual trigger with only the placeholder and no release decision |

For label repair and concurrent-tag retries, read [Release labels and publication](references/pr-labels-and-release.md). Route batched or partial publication recovery to `cratis-release-notes`.

## Default path

1. Read the diff; stage named paths for one logical, buildable unit and review `git diff --cached`. Before running affected checks, make the working-tree inputs match the index, including affected dependencies, build inputs and fixtures. Commit with an imperative subject only when exactly those inputs passed.
2. If authorized to deliver, check for an open train in the target repository first. Join it through `cratis-engineering-release-trains` instead of opening a competing pull request; only a documented train exception allows a split. The orchestrator owns opening the verified train.
3. Fetch the actual target with `git fetch <target-remote> <target-branch>`. On success, run `git merge --no-ff FETCH_HEAD` before another fetch. Run applicable local gates on the final state; push only the verified state, when authorized.
4. In the ignored `.ai-work` folder, write `pr-body.md` and `pr-notes.md` before submitting; use their literal paths for `<pr-body>` and `<review-notes>`. Choose one label by consumer impact. Where Cratis policy applies, run `node .cratis/ai/hooks/scripts/cratis-check-pr.mjs --body-file <pr-body> --label <label> --strict` from the root; pass `--base <branch>` for a non-default target. Exit `0` passes preflight, not CI.
5. The orchestrator opens once with `gh pr create --title "<title>" --body-file <pr-body> --label <label> --assignee @me`; pass `--base <branch>` if needed. Immediately post `gh pr comment <number> --body-file <review-notes>`, even for `no-release`.
6. Before merging, require every applicable check on the exact pushed head, not just policy. Use `cratis-orchestration-merge-gates` for final authorization, review, exact-head and queue checks; never submit a `major` for merge or queue. Stop at the authorized boundary.
7. Before finishing, verify the branch still reaches the intended commits and its checkout contains their changes. Verify on the pushed head and updated target as applicable. Reachability alone misses conflict-resolution losses and later reverts.

## Capability catalog

Example names are illustrative.

### History operations

- `git fetch <target-remote> <target-branch>` — update the target snapshot before integration.
- `git merge --no-ff FETCH_HEAD` — integrate that snapshot with a merge commit if it brings new history; never use plain `git pull`.
- A new commit — correct the previous commit; never amend.
- `git revert <sha>` — undo a change that has been delivered or shared.
- `git push` of new commits — update a pushed branch; never force.
- `gh pr merge --merge` — land a pull request when authorized; if the repository only allows squash merging, report it instead of working around it.
- `git worktree add <path> <branch>` — work on two things at once, outside the repository tree, instead of switching one checkout.
- `git merge-base --is-ancestor <sha> <delivery-ref>` and inspect the ref's content — confirm each commit and its intended effect survived.
- `git reflog`, then `git tag` and `git cherry-pick` — recover a commit missing from the branch; tag it first if otherwise unreachable.
- Never: `git rebase` (also `--onto`, `--autosquash`, `git pull --rebase`), squash or rebase merges, `git commit --amend`, `git push --force` or `--force-with-lease`, `git reset --hard` on shared work, history filters, `git gc --prune=now`, `git reflog expire`.

### Commits

- One logical unit — a fix with its spec, a new file with its wiring, a mechanical rename alone, an interface change with every implementation it forces.
- Split test — if reverting the commit would undo two unrelated things, make it two commits; order plumbing, then logic, then specs, then wiring when they separate cleanly.
- Subject — imperative, present tense, starts with a verb, at most 72 characters, no trailing period; a subject that does not fit means the commit is too large.
- Body — after a blank line, explains why rather than what; bullets for multi-part changes.
- Never committed — work in progress, code that does not compile, `WIP` or `Fix stuff` subjects, AI work records.
- Staging — `git add <paths>` for the current unit only, never `git add .` or `-A`; read `git diff --cached` before committing.
- Verification — check the affected projects and dependencies against the staged inputs; reuse a pass only for unchanged inputs; documentation-only commits run applicable content and link checks.

### Description shape

Applies where the body is intended as release notes or checked by Cratis policy.

- Lead — optionally one short `## Summary` of prose, or one lead paragraph of one to three sentences without a heading, never both, always first.
- Sections — only `## Added`, `## Changed`, `## Fixed`, `## Removed`, `## Security`, `## Deprecated`, in that order, each at most once, each holding bullets.
- Grouping — `###` sub-headings group bullets inside a section, never outside one.
- Change list — at least one real bullet, unless the label is `no-release`, where a summary alone is allowed.
- Bullet — the change a consumer compiles against, runs or observes, with the migration step for anything breaking; for example `- Orders can now be exported as CSV (#12)`.
- Code — fenced and inline code is shown as code and exempt from the keyword, link and issue-reference rules.
- Links — absolute `https://` links; `#anchor` and `mailto:` links pass; relative paths are rejected because they 404 on the release page.
- HTML comments — closed comments are stripped before publishing, so template hints in them are harmless; an unclosed comment is rejected; a body that is only a comment has no notes.
- Agent trace — when the called policy supports it and lists the author, add one trailing `<!-- agent-trace:v1 session=<value> -->` with optional `orchestrator`, `work`, `model` and `issue=Owner/Repo#n` fields (each once, no spaces in values); do not add attribution to visible notes.
- Editorial voice — no author-first-person narration, even in summaries and bullets; quoted UI text is allowed. Do not rely on CI to enforce this.
- Reviewer material — comment immediately after creation, even for `no-release`; never put it in the body.

- Exclusions — no reviewer results, provenance, delivery mechanics, placeholders or extra headings. Policy detects common forms, not every phrasing. See [Description rules](references/pr-description.md) when drafting or repairing notes.

### Issue references

| Written | Effect |
| --- | --- |
| `(#n)` ending the bullet that delivers the issue | Requests closure after publication when issue closing is enabled and permitted |
| `(#a) (#b)` | Requests closure of both |
| `(#a, #b)` | Rejected; it would close nothing |
| `(part of #n)`, `(see #n)`, `see #n` | Related; stays open |
| `(Owner/Repo#n)` | Another repository; closes nothing here |
| `(#n)` in the summary, a heading, mid-bullet or inside a comment | Rejected |
| `Closes`, `Fixes`, `Resolves`, `Refs`, `References` before a number or issue URL | Rejected |

Use `(#n)` only for verified issues fully delivered and authorized to close; never for the pull request's own number. The release parser can pick up markers elsewhere in published prose, so never rely on placement errors to keep an issue open.

### Release labels

- `major` — something a consumer compiles against, runs or relies on breaks; needs a human's explicit confirmation of that release and a human merge, every time.
- `minor` — a new capability a consumer can adopt; nothing existing changes.
- `patch` — a fix or internal change with identical contracts.
- `no-release` — nothing a consumer compiles against, runs or observes changes, such as documentation, CI, tooling or spec-only work; still passes every required check.
- Exactly one — set it in the creating command; swap it in one `gh pr edit --remove-label <old> --add-label <new>` so the pull request never carries two or none.
- `hotfix` — in batch mode only, bypasses the window for all eligible pending changes; add beside an intent label. An included `major` blocks automatic hotfix publication: the hotfix merge run fails with `error`, and later non-manual runs can remain `batched`.
- Batched release — nets reverts and excludes `no-release` and Dependabot before considering hotfix; highest intent wins, unlabeled changes add notes but no bump, and multiple descriptions combine by summary and section while keeping whole bullets and issue references.
- Cratis AI corpus — installed guidance is the product: `patch` corrects guidance, `minor` adds guidance or a required step, `no-release` covers tests, evaluations and CI; a release that changes hooks tells consumers to run `cratis ai update`.

### Local checker

Run `node .cratis/ai/hooks/scripts/cratis-check-pr.mjs` from the repository root:

- `--body-file <path>` — the draft to check; required unless `--pr` names an existing pull request.
- `--label <name>` — the proposed release labels, repeated or comma-separated; replaces the live labels.
- `--pr <selector>` — pass a number, URL or branch to `gh pr view` for live metadata; use `--pr ""` for the current branch without a repository override.
- `--add-label <name>` — model adding a label before submission.
- `--remove-label <name>` — model removing a label before submission.
- `--base <branch>` — the target branch when it is not the default branch.
- `--repo <owner/name>` — check against another repository than the checkout's.
- `--strict` — fail on warnings, including drift and bundled or cached rule fallback; use before submitting.
- Exit `0` — preflight passed under the rules used; without strict mode it may include warnings.
- Exit `1` — preflight failed, including invalid input or a strict warning.
- Exit `3` — unchecked: required rules were unavailable and no usable fallback existed.
- Rule lookup — fetch from the repository's policy caller; on failure a floating ref can use bundled rules, while a fixed ref generally needs its matching cached rules. The checker refuses a Cratis target with no recognized caller.

### Policy workflow inputs

Check the caller's workflow for which inputs its referenced policy supports.

- `runs-on` — select a different runner when the normal runner cannot run policy.
- `release-intent` — control the `main` release-label gate; use only when the repository deliberately differs.
- `extra-allowed` — allow additional root Markdown file names, comma-separated.
- `extra-allowed-paths` — allow additional documentation directory prefixes, comma-separated.
- `agent-authors` — list agent logins (comma- or newline-separated) to warn when a valid trace is missing on checked pull requests.
- `require-agent-trace` — make that warning a failure for listed authors, regardless of label.

### Release-action inputs and outputs

For workflow maintainers; use the repository's existing publication workflow when delivering a pull request.

- `github-token` — supply a token when the workflow token cannot read pull requests or write releases with the required scopes.
- `version` — use an explicit version for an authorized manual release instead of deriving it from intent.
- `release-notes` — supply the body for an explicit manual release when no pull request body will be read.
- `tag-prefix` — align version tags with a repository's naming convention.
- `major-labels` — map alternate labels to a breaking release.
- `minor-labels` — map alternate labels to a compatible feature release.
- `patch-labels` — map alternate labels to a fix release.
- `no-release-labels` — map alternate labels to intentional non-publication.
- `release-window` — opt into batching by setting the wait in minutes; use a scheduled trigger and serialize publication across triggers.
- `hotfix-labels` — map alternate labels to bypass the release window.
- `close-resolved-issues` — turn off issue closing when the workflow should only publish; enabled closing requires `issues: write`.
- `should-publish` — gate downstream publication jobs on intent after the release job succeeds.
- `version` (output) — version to publish under.
- `tag` — release tag to verify against the intended commit.
- `prerelease` — select prerelease artifact handling.
- `isolated-for-pull-request` — select pull-request-only publication when indicated.
- `previous-version` — identify the predecessor for release comparison, when known.
- `pull-requests` — inspect the included pull request numbers in a batched decision.
- `reason` — distinguish unexpected non-publication from an intentional skip or a pending batch.

### Shell guard

With a policy caller, the installed shell guard runs the partial preflight on literal `gh pr create` and `gh pr edit` commands:

- An inline `--body` or `-b` is refused; pass `--body-file` or `-F`.
- A command that writes the body file and submits it in one invocation is refused, because the guard reads the file before the command runs.
- `--label`, `--add-label` and `--remove-label` are applied to the live labels, and exactly one release label must result.
- A label-only edit is checked against the current body.
- Values of `--body-file`, `--label`, `--base` and `--repo` must be literal: stdin (`-`), variables and command substitutions are refused, as are a `cd` to a non-literal directory and any global option other than `-R`/`--repo` before `pr`.
- If neither live nor fallback rules are available, or Node is missing, it warns and allows; treat that as unchecked.

### Delivery authority

- A ship or land request authorizes the delivery chain only as far as repository policy permits; a commit-only or pull-request-only request stops there; review holds, release trains and explicit no-merge instructions win.
- Open no draft, placeholder or work-in-progress pull requests; open one when the checks pass for its inputs.
- One open release train per repository: route finished changes to the existing train first. `cratis-engineering-release-trains` owns split criteria for a named major, a security fix authorized in writing, or an accepted outsider issue; otherwise wait for a later train.
- A release label grants no authority; an agent never merges a `major`.

## References

- Read [references/commits.md](references/commits.md) when choosing commit boundaries, writing a message, staging, deciding when to commit, or tempted to rewrite history.
- Read [references/pr-description.md](references/pr-description.md) when writing or repairing a description, placing issue references, or keeping the notes true to the diff.
- Read [references/pr-labels-and-release.md](references/pr-labels-and-release.md) when choosing or changing the release label, handling a `major`, or grouping work into one pull request.

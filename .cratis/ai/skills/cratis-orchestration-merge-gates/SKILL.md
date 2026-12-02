---
name: cratis-orchestration-merge-gates
description: Use when deciding whether a lane's pull request may merge now during multi-lane delivery, including serial merge turns, predecessors, publish exclusion, overlap since CI and exact-candidate readiness. Not for a single-session CI gate (use cratis-engineering-ci-gates).
license: LICENSE
compatibility: Requires Git and the GitHub CLI (gh).
---

<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Merge in turn, on evidence

## Contents

- What a merge turn is
- Default path
- Capability catalog

## What a merge turn is

A merge turn lets the next authorized lane integrate one assembled pull request. A message grants neither readiness nor write authority: the brief names the merger, and fresh Git and GitHub evidence determines readiness. Keep the turn until GitHub confirms the intended merge commit, including when the repository queues the PR first.

Use `cratis-engineering-ci-gates` for gate content and run watching, `cratis-engineering-release-trains` to assemble the candidate, `cratis-orchestration-lanes` for briefs and handoffs, and `cratis-engineering-review-rounds` to commission and count reviews. An affected iteration check on a lane branch never substitutes for the Tier 1 ready-to-merge gate on the assembled candidate or the Tier 2 or CI integration gate.

Merge turns are SDK-independent; there are no SDK references for this workflow. For application work:

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

## Default path

Have a brief authorizing the effect, a named merger, the candidate and predecessors, a passing local gate on the assembled candidate, the expected CI and publish workflows, and bounded wait and handoff conditions. Follow [unattended guards](references/unattended-guards.md) and [merge turn state checks](references/merge-queue.md) for the operational procedure and example.

1. **Check authority, intent and method.** Read the open PR, release intent, applicable classic protection and active rulesets. Stop on unclear intent, draft, unmet review or policy, or incompatible merge method. `major` needs explicit human approval and a human merge: no agent merge, enqueue or auto-merge write. Only merge commits are allowed, including in a required queue.
2. **Prove exact-candidate CI.** Reconcile every expected context and workflow against trusted results on the current head or its identified test-merge commit as applicable. Missing, stale, pending, cancelled or failed is not green. A verified empty branch requirement set is valid; it does not waive the repository's delivery CI or the brief's gates.
3. **Prove ancestry and non-overlap.** All predecessors read `MERGED`. For each relied-on CI baseline, identify the immutable base it actually used and prove its place in the tested revision and current base history. Compare candidate paths with commits since that base, including reverted edits. Unknown input or any overlap blocks; refresh by merging the base into the head and obtain fresh CI.
4. **Guard the write.** Recheck inputs and publish activity immediately before writing. A no-overlap guarantee needs a shared interlock that actually excludes competing base updates and publishes through settlement; a read showing no active runs is only a snapshot. Hold the serial turn through landing. Use a snapshot alone only for an expressly authorized direct merge with that weaker contract.
5. **Bind one write to the verified PR head.** Prefer a direct merge commit when no queue is required. Otherwise use SHA-bound enqueue only when the brief authorizes admission and its automatic landing, the queue preserves the merge method and serial turn, and the interlock stays in effect through landing or confirmed withdrawal. Do not arm auto-merge to work around a missing prerequisite.
6. **Verify landing.** For a queue, track the actual merge group's required checks on its exact SHA, not the original PR checks. Admission, a green group or exit zero is not completion. Record the evidence and advance only when the intended head is included in the reported `MERGED` commit.

Stop and report the failed check, command and evidence rather than retrying in a loop. If a request might still land, report it as outstanding, keep the interlock and hand settlement back to the coordinator; a timeout is not withdrawal.

## Capability catalog

### Readiness and evidence

- **PR identity:** `headRefOid`, `baseRefName`, `baseRefOid` and `potentialMergeCommit` distinguish the candidate, target and current synthetic test merge; pin full SHAs, not branch names.
- **Release intent:** confirm the applicable release label and the actual contract impact before any write; refer ambiguous intent or `major` to the human owner.
- **Classic protection:** read branch protection for required contexts, their app restrictions, strict up-to-date checks, reviews and linear history, even if branch rules return none.
- **Active rulesets:** read the target branch's effective rules, including inherited rules, for contexts and their integrations, required workflows, review policy, allowed merge methods, linear history and queue settings.
- **Repository merge settings:** `mergeCommitAllowed` must permit merge commits; squash, rebase and linear-history-only policy are incompatible, not fallback methods.
- **Strict base policy:** classic `strict` or ruleset `strict_required_status_checks_policy` requires up-to-date integration; refresh a behind head rather than overriding it.
- **Draft and reviews:** `isDraft`, `reviewDecision` and the actual rules establish whether required reviews can pass; the review-round cap is three (the brief may lower it), and an Incomplete review is neither approval nor an extra round.
- **Merge state:** `mergeable` and `mergeStateStatus` diagnose conflicts, a behind head or blocked requirements; neither alone grants readiness.
- **Predecessor state:** `MERGED` is delivered; `OPEN` waits and `CLOSED` without merge stops the turn.
- **Checks and statuses:** compare the expected names and publishers to all pages of check runs and commit statuses on the effective SHA; present `success`, `skipped` and `neutral` can satisfy a check, but missing never does.
- **Head rollup:** `gh pr checks --required` filters reported head checks; useful for diagnosis, never a list of requirements, proof about the test merge, or an exit-code-only gate.
- **Workflow runs:** identify by repository, workflow, eligible event, commit and associated check suite when applicable; require successful completion for each mandatory run and immutable evidence of what it checked out.
- **Tested base:** use the run's recorded checkout/base evidence, not a merge base recomputed against today's target or the unqualified run head SHA.
- **Paths and history:** use the PR diff for candidate paths and the target's commit history since each tested base; include both sides of renames and any wider paths specified in the brief.
- **Refresh:** the branch owner merges the base into the head (`gh pr update-branch` where permitted); never rebase or substitute a rerun of the old run for fresh inputs.
- **Publish activity:** inspect all releasing workflows, including manual paths, for any not-completed run; report it instead of cancelling it.
- **Publish/merge interlock:** verify shared exclusion used by every relevant publisher and competing merger; workflow concurrency among publishers alone is not this interlock.

### Submission and settlement

- **Direct merge commit:** use the synchronous merge endpoint with method `merge` and the verified PR head in `sha`; a stale head or protection refusal stops the turn.
- **Merge commit text:** use `commit_title` or `commit_message` only when the repository requires custom text.
- **Queue policy:** `isMergeQueueEnabled` and `mergeMethod` decide whether and how GitHub queues; inspect actual membership, group size and strategy so grouping cannot bring an unauthorized candidate into this turn.
- **Queue timing:** build concurrency controls when checks are requested; minimum size and its wait control batching, and the check response timeout bounds late reports. These are repository policy, not settings to change to pass a turn.
- **SHA-bound enqueue:** `enqueuePullRequest` uses `pullRequestId` and `expectedHeadOid`; do not jump the queue or use an auto-merge request instead.
- **Queue state:** track `isInMergeQueue` and `mergeQueueEntry.state` (`QUEUED`, `AWAITING_CHECKS`, `MERGEABLE`, `UNMERGEABLE`, `LOCKED`); `UNMERGEABLE` or disappearing without merging is not delivered.
- **Merge-group checks:** verify required contexts and eligible `merge_group` runs on the actual group SHA; repeat for a replacement group, never borrow results from the PR SHA.
- **Auto-merge:** `gh pr merge` on a queue branch can arm auto-merge, even without `--auto`; `autoMergeRequest` exposes a pending request. Do not create one in this workflow.
- **Authorized withdrawal:** `dequeuePullRequest` takes the PR node ID in `id`; `gh pr merge --disable-auto` disables auto-merge, not a substitute for checking queue withdrawal. Re-read both states.
- **Branch deletion:** leave branches to `local-work-artifacts` (all profiles); `--delete-branch` is rejected for queues, does not delete a fork's remote branch and skips deletion while arming auto-merge. Repository `deleteBranchOnMerge` is separate.
- **Protection bypass:** never use `--admin` or bypass privileges; an incompatible or unmet policy is a blocker.
- **Confirmation:** record `state`, `mergedAt`, `mergeCommit` and the Git parent evidence; only the verified `MERGED` result advances the turn.

### Waiting and handoff

- **Event wait:** `gh event listen` with the PR URL and a bounded `--timeout` is off-path where preview subscriptions are available on github.com; read on attach and on wake because events can be missed or duplicated.
- **Subscription scope:** combine event types with repeated `--event` or a comma list; use `--subscription` to reuse an ID. Subscriptions expire after 24 hours and are account-limited.
- **Multiple events:** use `--count` for a bounded number of events or `--follow` to keep listening, always subject to the brief's time box.
- **State change:** `com.github.pull_request.state.changed.v1` wakes on merge, close, reopen or draft/readiness changes.
- **Review submitted:** `com.github.pull_request.review.submitted.v1` wakes to re-read the review decision, not to infer approval.
- **Head changed:** `com.github.pull_request.head.changed.v1` invalidates the old candidate evidence.
- **Check suite changed:** `com.github.pull_request.check_suite.status.changed.v1` wakes for head checks, not as evidence about a merge group.
- **Merge conflict:** `com.github.pull_request.merge_conflict.v1` wakes to recheck conflicts and hand back if blocked.
- **Blocked handoff:** send `blocker`, `need` and `since` at the brief's deadline; a pending merge or enqueue stays owned and protected until settled.
- **Unattended execution:** suppress prompts, time-box each command, detach long waits with a completion notification and never relax a guard.

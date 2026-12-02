<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Merge turn state checks

## Contents

- Setup
- 1. Check authority, intent and method
- 2. Reconcile exact-candidate checks and runs
- 3. Prove ancestry and non-overlap
- 4. Guard publishing and recheck inputs
- 5. Submit one head-bound request
- 6. Verify landing and settle the turn
- Bounded event wait
- Worked example

## Setup

Set the repository, PR number and an absolute scratch directory under the brief's ignored `<work-root>`. The names and numbers below are illustrative. Run Git from the checkout root and use an authorized remote for the target repository (not the contributor's fork). Run each command under the brief's time box with stdin closed; check command errors before using any output. Read-only evidence gathering is not permission to merge.

```bash
export GH_PROMPT_DISABLED=1 GIT_TERMINAL_PROMPT=0
repo=example-org/dispatch
pr=12
predecessor=10
remote=origin
```

## 1. Check authority, intent and method

Only the named merger can write. Verify the planned release impact and current labels against `cratis-commits-and-pull-requests`. Where required, verify exactly one applicable release label. Missing or ambiguous intent blocks; `major` goes to the human for explicit approval and human merge, without an agent merging, enqueueing or arming auto-merge. A PR-only or admission-only instruction does not authorize an auto-merge request; even queue admission must be authorized to result in automatic landing under queue policy.

```bash
gh api graphql -F owner="${repo%/*}" -F name="${repo#*/}" -F pr="$pr" -f query='
query($owner: String!, $name: String!, $pr: Int!) {
  repository(owner: $owner, name: $name) {
    mergeCommitAllowed
    pullRequest(number: $pr) {
      id state headRefOid baseRefName baseRefOid potentialMergeCommit { oid }
      isDraft reviewDecision mergeStateStatus mergeable autoMergeRequest { enabledAt }
      isMergeQueueEnabled isInMergeQueue
      mergeQueue { configuration { mergeMethod maximumEntriesToMerge } }
      mergeQueueEntry { id state }
    }
  }
}' --jq .data.repository < /dev/null
gh pr view "$pr" -R "$repo" --json labels < /dev/null
```

Pin `pr_id` and `pr_head` to `id` and `headRefOid`, `base` and `base_tip` to `baseRefName` and `baseRefOid`, and record the test-merge SHA when available. Read the actual branch's current tip and protection, and all pages of its active rules (including inherited rules). Use `jq` to URL-encode a branch name with slashes:

```bash
base_api=$(jq -nr --arg ref "$base" '$ref | @uri' < /dev/null)
gh api "repos/$repo/branches/$base_api" < /dev/null
gh api "repos/$repo/branches/$base_api/protection" < /dev/null
gh api --paginate "repos/$repo/rules/branches/$base_api" < /dev/null
```

The classic protection response supplies `required_status_checks` (`checks` with `context` and `app_id`, `contexts`, and `strict`), `required_pull_request_reviews`, and `required_linear_history.enabled`. Rulesets add `required_status_checks` (`required_status_checks` entries with `context` and `integration_id`, and `strict_required_status_checks_policy`), required workflows, and other branch rules. A verified absence of classic protection, such as an accessible unprotected branch and a `Branch not protected` response, is not an error in the policy. A missing permission, ambiguous 404, incomplete page or unreadable policy is not absence; ask an authorized reader. An empty ruleset response cannot rule out classic protection.

Proceed only for an open, non-draft PR with required reviews and other branch requirements satisfied as applicable before submission. Check required review counts and special conditions such as Code Owners and approval of the latest push; use `reviewDecision` and the merge box as evidence, not a replacement for the policy. Treat conflicts, unresolved requirements and uncomputed mergeability as blockers. If strict protection applies, refresh a head that does not include the current base. Do not assume `CLEAN` proves the lane gates.

Require `mergeCommitAllowed`, `merge` in any applicable `pull_request.allowed_merge_methods` rule, and no enforced linear-history requirement. For a required queue, verify its effective `mergeMethod` is `MERGE` and that queue membership and grouping cannot land another candidate under this turn. An incompatible policy blocks; neither rebase nor squash is a fallback. If already queued or auto-merge is armed, reconcile that outstanding write with its owner; do not submit another.

## 2. Reconcile exact-candidate checks and runs

Build the expected inventory from both protection systems in step 1, plus repository CI policy and the brief. List each required context and expected publisher, and each required workflow (identify by source and workflow path/ID, not display name alone). For a required workflow that is not a named status context, separately verify that workflow's result and GitHub's policy decision. No expected branch contexts is valid **only** after both policy sources were checked. Still require delivery evidence from the appropriate CI runs; an empty set neither invents a required check nor waives the tested-base proof.

Use the PR's checks box and identified `potentialMergeCommit.oid` to determine the effective SHA: if the test merge has a status, GitHub requires the test merge to pass; otherwise the head must pass. Confirm the current test merge combines the pinned head and base when relying on it. Do not fall back to a known-green head when the effective test-merge checks are missing or failing. Use each explicitly required delivery run's actual checkout and trigger to determine what it tested. Read reported checks and statuses for the exact SHA being reconciled:

```bash
gh api --paginate "repos/$repo/commits/$check_sha/check-runs?filter=all" \
  --jq '.check_runs[] | {name, head_sha, status, conclusion, app: .app.id, check_suite}' < /dev/null
gh api --paginate "repos/$repo/commits/$check_sha/status" \
  --jq '{sha, statuses: [.statuses[] | {context, state, creator, target_url}]}' < /dev/null
gh api "repos/$repo/actions/runs/$run_id" \
  --jq '{workflow_id, path, event, status, conclusion, head_sha, head_repository, pull_requests, check_suite_id, display_title}' < /dev/null
```

A required check must be present on the effective SHA from the allowed source in the current applicable suite, completed with `success`, `skipped` or `neutral`; a commit status must be `success`. If both a check and a status share a required name, both must pass. Verify the configured publisher, not a coincidentally named context or user; when the API result doesn't prove the publisher, inspect the trusted merge-box evidence or stop. Missing is not skipped. For Actions, match the check suite and job to the latest applicable run and attempt for that workflow, verify the eligible event and PR/repository identity, and require `completed` with `success` for mandatory runs. A `workflow_dispatch` job does not satisfy a required PR ruleset check even if it uses the right SHA. For an external publisher, verify its equivalent trusted result and inputs. Retain the exact head, event base and actual checked-out commit from trusted run metadata, logs or results. A workflow run's `head_sha` by itself does not identify its checkout or prove what base it tested.

`gh pr checks --required --json name,workflow,bucket` is useful for diagnosing reported head contexts only. `pass` and `skipping` are acceptable **reported** outcomes; `fail`, `pending` and `cancel` are not. The JSON exit status is not a pass signal. A non-JSON invocation can exit zero on cancellation, and “no required checks reported” cannot distinguish missing requirements from verified absence.

## 3. Prove ancestry and non-overlap

For every predecessor, read `gh pr view "$predecessor" -R "$repo" --json state < /dev/null`. Only `MERGED` passes. Then fetch the target and the candidate from the target repository's PR ref. Require full history and that both fetched refs still match step 1; a changed input invalidates the turn evidence.

```bash
git fetch "$remote" "refs/heads/$base" < /dev/null &&
  test "$(git rev-parse FETCH_HEAD)" = "$base_tip" &&
  git fetch "$remote" "refs/pull/$pr/head" < /dev/null &&
  test "$(git rev-parse FETCH_HEAD)" = "$pr_head" &&
  test "$(git rev-parse --is-shallow-repository)" = false
```

For **each** relied-on CI baseline, identify `tested_base`, the immutable target revision actually integrated into the tested code. A PR test-merge run can prove it with the recorded test-merge commit and its parents (the event's base and head), if that commit was actually checked out. For a head-only checkout, use the recorded integrated base and prove it is an ancestor of the built head. A recorded event base is not proof it was tested if the checkout overrode the ref. Never derive the tested base from today's base, the run's display name without corroboration, or an unverified assumption about checkout. When evidence is missing, ask the workflow owner to supply it or refresh and obtain new CI that records it.

Prove `tested_base` is an ancestor of the actual `tested_revision` and of the pinned `base_tip`. Prove the tested input belongs to the pinned `pr_head` as above. For the candidate paths only, use the current PR's diff base: obtain the unique merge base of the pinned head and target with `git merge-base --all`, stop if it is ambiguous, and use it as `pr_start`. Do not reuse `pr_start` as tested-base evidence. Set `candidate_paths` to a scratch file; repeat the history check for each proven baseline:

```bash
git merge-base --is-ancestor "$tested_base" "$tested_revision" < /dev/null &&
  git merge-base --is-ancestor "$tested_base" "$base_tip" < /dev/null &&
  git diff --no-renames --name-only -z "$pr_start" "$pr_head" -- > "$candidate_paths" < /dev/null
```

```bash
check_overlap() (
  blocked=0
  while IFS= read -r -d '' path; do
    changes=$(git log --full-history --sparse --diff-merges=separate \
      --no-renames --format= --name-only "$tested_base..$base_tip" -- \
      ":(top,literal)$path" < /dev/null) || exit 1
    if [ -n "$changes" ]; then
      printf 'Overlap: %q\n' "$path"
      git log --full-history --diff-merges=separate --oneline --name-status \
        --no-renames "$tested_base..$base_tip" -- ":(top,literal)$path" < /dev/null || exit 1
      blocked=1
    fi
  done < "$candidate_paths"
  exit "$blocked"
)
check_overlap
```

The check passes only when it exits zero with no overlapping path. It walks commits and merge-parent diffs, so a target edit and its revert both count even when a net diff is empty. It intentionally errs on the side of refreshing and counts both paths of renames. Include any wider path scopes required by the brief; file paths are not a check for semantic coupling across files. On overlap, the branch owner merges in the base and obtains CI on the resulting revision. Do not rebase or rerun the old event: a rerun reuses its original commit and ref.

## 4. Guard publishing and recheck inputs

For a no-overlap guarantee, use the repository's verified shared interlock: obtain exclusive admission against other base updates and publishes, wait for prior publishing to drain, and hold the interlock through merge confirmation or confirmed cancellation/withdrawal. It must cover every publisher and contender, including manual dispatch, queued deliveries and alternative entry points. For queued landing it must remain effective while GitHub, not the agent, owns the write; it must keep the authorized head, release intent and candidate scope valid through landing. A publish workflow's concurrency setting, a lane lease alone or an interlock that expires while the request can still land is insufficient. If no such contract is in place, stop; only an expressly authorized direct merge may use the weaker snapshot check. Neither the snapshot nor the expected-head parameter prevents a race with a new publish or a change to the base.

Under that guard, re-read head, base, test-merge identity if relied on, policy, intent and readiness before writing. Any change invalidates the evidence. As the last read before the write, check every publishing workflow, including manual release paths, using its file name or ID in `workflow`:

```bash
gh api --paginate "repos/$repo/actions/workflows/$workflow/runs" \
  --jq '.workflow_runs[] | select(.status != "completed") | {id, status}' < /dev/null
```

Require a successful read with no result for every publisher. Any run still queued, waiting, requested, pending or in progress blocks as much as an executing publish. Include non-Actions publishers in the interlock and use their equivalent activity evidence. Never cancel another owner's publish.

## 5. Submit one head-bound request

**Default, when the branch does not require a queue:** use the synchronous merge endpoint. This endpoint does not enqueue or arm auto-merge. Require `merged: true` and record the returned SHA; still verify landing in step 6.

```bash
gh api --method PUT "repos/$repo/pulls/$pr/merge" \
  -f sha="$pr_head" -f merge_method=merge < /dev/null
```

**Required queue only:** after verifying admission authority, method, grouping, pre-admission CI and the interlock, enqueue the current head explicitly. Do not use `gh pr merge` as an enqueue-only call: it uses the auto-merge mutation and can arm auto-merge when checks are pending. The enqueue request's expected head guards admission, not a later publish or base update.

```bash
gh api graphql -f id="$pr_id" -f head="$pr_head" -f query='
mutation($id: ID!, $head: GitObjectID!) {
  enqueuePullRequest(input: {pullRequestId: $id, expectedHeadOid: $head}) {
    mergeQueueEntry { id state }
  }
}' --jq .data.enqueuePullRequest.mergeQueueEntry < /dev/null
```

Expect a queue entry, not a merge. A null result, SHA rejection or inability to enforce protection blocks. On an ambiguous timeout or lost response, read actual state and reconcile the potentially outstanding write before any further action. Never retry with an unbound SHA, choose a different merge method or bypass protection.

## 6. Verify landing and settle the turn

For a queued PR, identify the actual merge group containing the verified head from the queue's group/check details and trusted run or `merge_group.checks_requested` event metadata. Pin its group SHA (`merge_group.head_sha`) and ref (`merge_group.head_ref`). Fetch that ref while it exists (or retain trusted group evidence), verify the SHA, the group's base and inclusion of the authorized PR head, and reconcile required checks and runs on **that SHA** as in step 2. Required Actions workflows must report for `merge_group`; a green `pull_request` run for the same PR does not count. If GitHub rebuilds the group, use the replacement's evidence. Track the entry and checks within the brief's limit using the CI watch from `cratis-engineering-ci-gates`; a PR-head event subscription is not a group check watch. Verify stored group evidence if GitHub lands before the read. If the group cannot be identified or its checks cannot be verified, do not report successful delivery.

`QUEUED`, `AWAITING_CHECKS`, `MERGEABLE` and `LOCKED` are not delivered. Investigate missing group checks, including workflows that do not trigger for `merge_group`. A changed head, failed group, `UNMERGEABLE`, or a PR leaving the queue without merging stops this turn. If the brief authorizes withdrawal, use `dequeuePullRequest(input: {id: ...})` with the PR node ID; if an auto-merge request exists, disabling it with `gh pr merge --disable-auto` is a separate authorized operation. Read both states and confirm no write remains armed, or reconcile an already completed merge. On timeout or uncertainty, send `blocked`, hand the outstanding request and interlock to the coordinator, and do not give the next lane a turn.

```bash
gh pr view "$pr" -R "$repo" --json state,headRefOid,mergedAt,mergeCommit < /dev/null
```

Require `MERGED` with a merge commit for the authorized head. Fetch the resulting commit from the target, verify its parents and the inclusion of the verified head in Git; confirm it matches the intended merge (for a direct merge the verified head is its second parent). For a queue also retain the successful exact-group evidence and its association with that landing. Record policy, head, tested bases, predecessors, publishes, any group SHA and checks, commands and results, and merge SHA. Only then release the serial turn as delivered. A confirmed removal with no pending write settles the request as **not delivered**, not as success.

## Bounded event wait

Off-path: if GitHub CLI event subscriptions are enabled on the account, listen on the relevant PR, here the predecessor. Use the brief's bound in `wait_limit`; detach beyond the threshold. Without subscriptions, use the coordinator's handoff rather than polling.

```bash
gh event listen --resource "https://github.com/$repo/pull/$predecessor" \
  --event com.github.pull_request.state.changed.v1 --timeout "$wait_limit" < /dev/null
```

The listener exits zero after the first event and 8 on timeout. Add review-submitted, head-changed, check-suite or conflict events when waiting for those changes, by repeating `--event` or separating types with commas. Read current state after attach and on wake; the event contains an API URL, not a decision, and can duplicate or miss changes. On timeout send `blocked`, not permission to proceed.

## Worked example

The dispatch PR targets the next serial turn. Its predecessor reads `MERGED`; protection allows merge commits and CI proved the exact current candidate. The target changed `Routing/Dispatch.cs` after the recorded tested base, then reverted that edit. The target's net diff is empty for the path, but step 3 reports both commits. Record the path and commits and hand the turn back without a write. The branch owner merges in the new base, obtains fresh CI, and the merger repeats the checks before requesting a turn.

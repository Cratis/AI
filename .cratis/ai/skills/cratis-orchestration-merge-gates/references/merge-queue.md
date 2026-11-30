<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Merge queue state checks

Each check reads GitHub or Git state immediately before the merge. The final
request changes GitHub state and is for the authorized merger only. Use the REST
API through `gh api`. Set `repo` to `owner/name`, `predecessor` and `pr` to the PR numbers, and
`run_id` to the relied-on CI run ID. Stop after any failed command. Gate
content and run watching stay in `cratis-engineering-ci-gates`.

## 1. Predecessors are merged

```bash
gh api "repos/$repo/pulls/$predecessor" --jq '{state: .state, merged: .merged}'
```

Proceed only when `merged` is `true`. A closed pull request with `merged:
false` was abandoned, not delivered: stop and report it.

## 2. No publish is active

```bash
gh api --paginate "repos/$repo/actions/workflows/$workflow/runs" \
  --jq '.workflow_runs[] | select(.status != "completed") | .id'
```

Set `workflow` to the repository's publish workflow ID or file name. Proceed
only when the query succeeds and lists no IDs. Report any returned IDs; never cancel another
owner's publish run (see `cratis-engineering-ci-gates`).

## 3. No overlapping change on main since CI ran

Identify `tested_base`, the immutable main revision the workflow actually
tested against. A run head SHA identifies the run head, not that base. Refresh
`origin/main` with authorized Git fetch access. Set `candidate_path` to a
repository-relative path the delivery touches; repeat the check for each path.

```bash
git fetch origin refs/heads/main:refs/remotes/origin/main &&
  git merge-base --is-ancestor "$tested_base" origin/main &&
  git log --oneline "$tested_base"..origin/main -- "$candidate_path"
```

Proceed only when the commands succeed and the log is empty for every
candidate path. If the tested base is missing, unprovable or not an ancestor
of current main, refresh the branch as required and run CI again.

## 4. The run belongs to the current head

```bash
pr_head=$(gh api "repos/$repo/pulls/$pr" --jq '.head.sha') &&
  run_head=$(gh api "repos/$repo/actions/runs/$run_id" --jq '.head_sha') &&
  test -n "$pr_head" && test "$pr_head" = "$run_head"
```

A nonzero exit means the match was not proved. Also verify the required run
completed successfully and is the expected workflow for this pull request.

## 5. Bind the authorized merge to the verified head

For a direct merge, supply the SHA you just verified. For example, when the
repository uses merge commits:

```bash
GH_PROMPT_DISABLED=1 gh pr merge "$pr" --repo "$repo" --merge \
  --match-head-commit "$run_head" < /dev/null
```

Use the repository's required merge strategy. If GitHub requires a merge
queue, keep its protection: omit the strategy flag and still pass
`--match-head-commit`. Queue admission or auto-merge setup is not a completed
merge. Verify the required merge-group checks for the queued candidate and
do not advance the turn until GitHub confirms the pull request merged. If its
head changes before completion, stop and recheck the current head and all
gates. If GitHub rejects the SHA or cannot enforce it, stop and report
it; never retry without the SHA or bypass branch protection.

## Worked example

Candidate pull request 12 depends on pull request 10. Its CI run 900 was green.

1. Predecessor: `pulls/10` reports `merged: true`. Passes.
2. Publish: the workflow query succeeds and lists no IDs. Passes.
3. Overlap: the recorded tested base predates a commit on main; the path check
   for `Source/Api` prints that commit, which changed `Source/Api`. Fails.

The lane does not merge. It reports "turn blocked: main changed `Source/Api`
after the tested base" with the commit id, then hands the turn back to
`<coordinator>`. After updating the branch it needs a new run on the new head;
the old green run proves nothing for it. The merge proceeds only when the three
state checks (predecessors merged, no publish running, no overlap since CI ran)
all hold, CI matches the current head, and the authorized merge request is
bound to that SHA. The lane records the commands and their results.

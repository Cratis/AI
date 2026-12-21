# Release decisions and prereleases

## Single-PR release

First check the repository's Publish trigger, branch and path filters. A
workflow skipped by filters never asks the release action for a decision. A
push-based workflow looks up the merged PR for the commit; a PR-based workflow
uses the event payload. Closing a PR without merging it is not a release. A
normal merge with one bump intent increments the highest stable release version
(or starts from the highest existing version tag when there is no stable
release; with neither, the first release bumps from zero). The branch name does
not select the version of a merged PR.

The action's main stage decides and sets outputs; its successful post stage
creates the GitHub release (with `defer-release`, the `finalize` action does). Let artifact-publish jobs depend on the release job,
so they wait for that post stage, and verify the exact tag exists and points at
what you meant to ship. Release creation is a no-op when the commit is already
released, even if an explicit version returned `should-publish`. A competing
release that claims the same tag for a different commit fails. Check final job
results and artifact availability, not just the output from the main stage.

For bad labels, correct the PR and rerun a push-triggered workflow; rerunning a
PR-triggered workflow replays the original labels. If the repository allows
manual dispatch, recover with an authorized explicit version and the merged
PR's release notes. For an explicit version, notes omitted or empty after
comment stripping use GitHub's generated notes. For issue closure, end a note
bullet with `(#n)` only when the issue is actually resolved; a mention in prose
or a cross-repository reference does not close it.

## Batching

With a positive release window, collect eligible merged PRs since the latest
stable release tag, through the event target commit. Build that exact commit.
The oldest pending merge starts the clock; later merges do not reset it. Add
a schedule to flush the batch without another merge and use the same concurrency
group with `queue: max` for push, PR, schedule and manual triggers; never cancel
an in-flight publish to make room for a newer one.

- **Inclusion** - exclude Dependabot and deliberate `no-release` changes; revert pairs cancel. Conflicting intents on a PR are an error. Unlabeled included PRs can add notes but not a bump; if no included PR supplies a bump, nothing ships. The highest eligible intent wins and the included PRs supply the notes.
- **Hotfix** - publishes the whole pending batch early, not just the hotfix. With a pending major, the hotfix's own merge run fails; later automatic runs warn and keep the batch pending. Do not bypass the major approval with another run.
- **Manual flush** - if authorized, dispatch without a real version (blank or the `0.0.0` placeholder) to release all eligible pending changes now. Have a human approve the break and version before releasing a batch with a major; a major PR still requires a human merge. A real explicit version overrides batching and uses explicit-version notes, not aggregated batch notes.
- **History fallback** - a release tag off the target's first-parent history makes the action fall back to single-PR behavior. Without a release or version tag, it also falls back if its bounded first-parent search cannot reach the root. Check the warning before treating the result as a batch.

## Pull-request prereleases

Do not open a draft to obtain CI proof. An open PR can publish packages before
merge; use this path only with express prerelease authorization and a matching
workflow. Check a version-shaped head branch first, then the base. A plain
semantic version yields `<version>-pr<number>.<short-sha>`, isolated to the PR.
For a branch version with a prerelease suffix, the action keeps only the first
prerelease identifier and appends the short head SHA; this is a shared channel
unless the identifier equals the PR's own marker. With neither branch
specifying a version, only an open draft gets an isolated prerelease based on
the latest release version.
PR-derived prereleases do not create a GitHub release; a manually specified
prerelease version can. Treat close-triggered cleanup as workflow-specific:
Arc calls a cleanup workflow on close; never treat a shared version as isolated.

Arc calls its prerelease workflow only on eligible PR runs and gates it to
same-repository PRs. Its NuGet push to GitHub Packages is enabled, but its npm
publish steps are not. Check target feeds and actual publish results rather
than inferring them from the action's output.

## Decision reasons

- `release` - release selected; check the post stage and publish jobs.
- `prerelease` - prerelease selected; check the intended channel and publish jobs.
- `no-pull-request` - no PR resolved for this event or commit.
- `not-merged` - the PR closed without merging.
- `no-release` - the PR explicitly opts out of publication.
- `dependabot` - the PR author is excluded from publication.
- `already-released` - the commit already has a release; inspect that release rather than cutting another one.
- `no-prerelease-version` - the open PR does not qualify for a prerelease.
- `placeholder-version` - a placeholder outside batch mode forces no release.
- `batched` - pending work is still waiting; check the expiry or major warning in the decision log and step summary.
- `nothing-pending` - no eligible pending batch, including an already covered event.
- `no-label` - no bump intent supplied; fail verification rather than silently losing the intended release.
- `error` - a decision failed closed, including conflicting intents or a hotfix merge blocked by a pending major; inspect the decision and fail verification.

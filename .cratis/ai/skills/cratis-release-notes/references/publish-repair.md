# Repair published notes or recover a Publish run

## Contents

- Repair an already-published release
- Verify issue closure
- Recover a lost or failed release
- Batched releases

None of these operations is authorized by a drafting request. Do each only when the request covers it; otherwise propose it.

## Repair an already-published release

The GitHub release body is a snapshot, not a live view of a PR. Editing a merged PR or retrying release creation does not correct that snapshot.

1. Read the published body (`gh release view <tag> --json body`) and reconcile it with all changes between the preceding shipped release and this tag. Keep the facts; remove disallowed headings, review and verification lines, internal status and closing keywords, and turn relative links into `https://` URLs. Never invent changes, versions or issue numbers.
2. Publish the corrected text with `gh release edit <tag> --notes-file <file>`, only when the request authorizes editing that release.
3. Read the body back with `gh release view <tag> --json body` and compare it with the corrected text. If it differs, correct and repeat the authorized edit and read-back, or report the blocker rather than claiming the repair succeeded.
4. Report the repair's scope: Studio's Playbill notes and the CLI's history are embedded at build time. Neither changes in a shipped binary when GitHub notes change. If the correction must reach in-app or offline readers, hand off to the repository's release process to carry it into a future artifact; do not replace a shipped version.

## Verify issue closure

The release action attempts closure at creation, not on edits. Publishing a corrected pending PR description does not prove closure authorization: an edit at or after merge prevents the action from verifying what that PR authorized at merge time. A refused close only logs a warning.

- For each `(#n)` in the release body, confirm that it is a same-repository issue and the shipped artifacts fully delivered it. Read the current issue state and check the run log for skipped or failed closures.
- For any fully delivered issue left open, close it with a comment naming the release only when explicitly authorized; otherwise list it as a proposal. Leave partial deliveries open.

## Recover a lost or failed release

Before re-running a failed or cancelled Publish run, check whether a release already contains the change:

```bash
git merge-base --is-ancestor "$merge_commit" "$release_tag"
```

Exit 0 means the tag contains the change: recover that version, not a new one. Exit 1 means it does not. Any other exit means the check failed. A tag does not prove delivery: verify its target, the release body, each downstream publishing or indexing job, and the artifacts in their destination before reporting it shipped.

**Before selecting a recovery route**, read the actual Publish workflow for the intended ref. Confirm which triggers exist and what each reads, whether it calls the release action, how its version input and placeholder work, what commit it tags and builds, and how downstream jobs decide whether to run. Reruns keep the original event and commit; a new dispatch can target a newer one. For a new release, compare the previous shipped tag to the exact intended target, including changes from other merges. Reconcile the notes with that entire range, not just the PR whose run failed. If the target advances, reassess the range before publishing.

| Symptom | What to verify and do |
| --- | --- |
| Nothing published, action `reason` is `no-label` or `error` | Read the decision log even if the workflow is green. Check for missing or conflicting intent labels, a version decision failure, or a multi-PR batch with no collected change section. Correct the offending labels or notes. A push-triggered action can re-read PR metadata on rerun; a `pull_request` rerun replays the old event's metadata. Use an explicit-version dispatch only if the workflow supports it, with the verified notes for its full target range. If no safe trigger exists, propose recovery to the maintainer instead of improvising a release. |
| Release creation fails with a 403 because the target's workflow files differ from the default branch | Rerunning the old target does not fix workflow drift. If an authorized dispatch can target the current default branch, verify its commit, range, notes and gates first. For another 403, diagnose permissions or credentials instead. |
| The release step reports that a tag belongs to another commit | Verify the tag owner and whether the intended change already shipped. Do not move or delete the tag. If the version was calculated, retry only after confirming the decision will use the new base. A fixed-version rerun reuses the colliding version; choose a new version only if an unreleased range genuinely needs releasing. |
| Release exists but publishing failed | Inspect which artifacts are missing. A full rerun may report `already-released` and skip jobs gated on `should-publish`; some workflows deliberately recover the same tag. Retry failed jobs if they reuse the verified version, or use the workflow's same-tag recovery route. Confirm the artifact jobs ran and the artifacts exist. |

Two paths that differ from a generic manual release:

- **Chronicle.Go:** Publish is push-only. On an indexing failure, rerun the failed jobs; the workflow can also recover `already-released` by selecting the same stable tag for that commit, verifying its target, and retrying module indexing. Verify the public Go proxy download before calling it recovered.
- **Components:** Dispatch bypasses the release action and must target `main`. The placeholder `0.0.0` is a no-op; use an approved explicit stable version and the complete verified notes for the target range. The dispatch path verifies tag ownership and allows a same-commit retry of the latest tag without rewriting its release notes. It never closes issues. Verify the npm jobs and published packages; follow up on any open issues separately.

An explicit-version release **through the action** uses `release-notes` for both the body and closure authorization. Pass the verified body, not the workflow's default filler, and verify any closures after publishing.

## Batched releases

If Publish routes a dispatch with a positive release window and an empty version or `0.0.0` to the action's batch path, a successful release ships **the entire pending range**, including any major, not just the hotfix. Obtain authorization for that range and human confirmation for the major. With a major pending, the hotfix's own merge run fails, but later automatic runs leave the batch pending with `batched`; retries do not make it safe to ship the hotfix alone.

The batch action reads pending descriptions and labels afresh. Correct the text while pending, then verify closure separately: the text can publish even when the description at merge cannot be verified. Once the release exists, repair it like any other published release. For diagnosing what's still pending, use `cratis-platform-prepare-release-pr`.

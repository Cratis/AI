<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Select the release label

## Contents

- Default
- The four labels
- What takes no-release
- A major release needs a human
- Setting and changing the label
- Confirm publication and recover failures
- Group related work into one pull request
- Cratis/AI corpus changes

## Default

Follow the repository's own label scheme. Check whether it calls Cratis policy, runs `cratis/release-action`, or both. Policy checks the intent; it does not publish. When the repository derives releases from pull requests, the label on a merged change tells the action whether and how to bump the version.

## The four labels

Choose by what a consumer observes after upgrading, not by which folder changed.

| Label | Consumer impact |
| --- | --- |
| `major` | Something they compile against, run or rely on breaks: a removed or renamed public type, a changed wire or persisted shape, a changed result |
| `minor` | A new capability they can adopt; nothing existing changes |
| `patch` | A fix or internal change with identical contracts |
| `no-release` | Nothing they compile against, run or observe changes |

- Set **exactly one**. In single-PR mode, conflicting intent stops the release decision with `reason=error`; a merged PR without intent yields `reason=no-label`. A caller can fail its Publish workflow on these reasons; the decision alone need not fail the run. The enabled policy intent check rejects both on applicable pull requests into `main`.
- `no-release` is a decision, not an omission. It does not excuse the pull request from any required check: a workflow or spec change can break the pipeline for everyone without ever being released.
- If a consumer could not tell the difference by upgrading, there is nothing to version. An unnecessary `patch` burns a version and buries the releases that matter. When genuinely unsure, ask.
- Use only `no-release` for Dependabot pull requests. The policy intent check exempts them and the release action skips them. The `major`, `minor` or `patch` Dependabot adds describes the dependency's version, not this product's.

## What takes no-release

A pull request that touches **only** these:

- Documentation: anything in the `Documentation` folder, READMEs.
- CI and repository automation: `.github/workflows/**`, `.github/scripts/**`, `CODEOWNERS`, issue and pull request templates.
- Specs and tests: `*.Specs/**`, `when_*/**`, `for_*/**`, `Integration/**`, test-only fixtures.
- Build and tooling configuration that changes no shipped artifact: lint and editor configuration, local scripts.

The test is outward effect, not location: a change under a source folder that only touches specs ships nothing, and a one-line change to a published package's behavior does.

## A major release needs a human

`major` is the one label a ship request does not authorize through to merge.

- Prepare the branch, commits, push and pull request with the `major` label as for any other change.
- Before the merge, stop and ask a human to confirm this major release: name the exact breaking change, who is affected and how, and the resulting version. A generic "ready to ship?" is not this checkpoint.
- A human merges it after an explicit yes. An agent never merges a `major` pull request, also not after the confirmation, and an earlier "ship it" that named `major` does not answer the question.
- The checkpoint is per release, not per conversation. One confirmed major does not authorize the next.

## Setting and changing the label

Set the label in the creating command, and swap it in one command so the pull request never carries two or none (`<pr-body>` is the literal path of the draft in the ignored `.ai-work` folder):

```bash
gh pr create --title "<title>" --body-file <pr-body> --label patch --assignee @me
gh pr edit 123 --remove-label minor --add-label patch
```

Fix a wrong label in one edit. Whether it starts a new policy run depends on the repository's subscribed events. Policy prefers live metadata but can fall back to the event payload. Before merging, require every applicable check on the exact pushed head, not only policy.

## Confirm publication and recover failures

Check the decision reason, then verify the release tag points to the intended commit and the expected artifacts are published. If the notes request issue closure, verify the issue separately; closing runs after release creation and can be disabled or fail without failing publication.

- Wrong label on a merged single-PR release that did not publish: a `push`-triggered release can pick up the corrected label on retry because it looks up the pull request. A `pull_request` retry replays the original event. Use `cratis-release-notes` for authorized recovery if this is not a clean retry.
- A concurrent run claimed the tag for a different commit: first confirm who owns the tag and whether the intended change already shipped. Retry a calculated-version run so it can choose a new version. Do not retry with the same fixed manual version; an authorized manual release needs an unused version.
- Batches net reverts and exclude `no-release` and Dependabot before evaluating `hotfix`. An eligible hotfix bypasses the window for the whole pending batch; a pending `major` causes the hotfix merge run to fail and other automatic runs can leave the batch pending. Hand off major approval and batch or partial publication repair through `cratis-release-notes` rather than treating a label edit as recovery.

## Group related work into one pull request

Check for the repository's open train before opening anything. Join it with verified work as separate commits; the orchestrator opens the train if none exists. Follow `cratis-engineering-release-trains` for the split exceptions: a named major awaiting confirmation, an urgent security fix authorized in writing, or an accepted outsider patch or minor issue. Other unrelated or riskier work waits for a later train. Check the workflow effects before absorbing open pull requests; merging one separately can trigger publication.

## Cratis/AI corpus changes

Installed skills, rules, prompts and hooks are the product there, not internal documentation. Use `patch` to correct existing guidance, `minor` for new guidance or a new required step, and `no-release` for tests, evaluations or CI changes that consumers do not see. A release that changes a hook script or its wiring says in its notes that consumers run `cratis ai update`.

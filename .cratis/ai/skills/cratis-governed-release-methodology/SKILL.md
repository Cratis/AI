---
name: cratis-governed-release-methodology
description: Use when planning release assurance for a Cratis artifact - classifying what ships, choosing an assurance tier, deciding which evidence, supply-chain receipts, control attestations, canary, promotion and recovery disposition a claim needs, or wording whether a release is available, preview or supported. Not for choosing the release label, writing the release note or explaining why a merge has not released yet (use cratis-platform-prepare-release-pr), assembling a release candidate (use cratis-engineering-release-trains), repairing a published release or a failed Publish run (use cratis-release-notes) or speeding up a publish workflow (use cratis-ci-pipeline-performance).
license: MIT
---

# Governed release methodology

## Contents

- How governed release works
- When to use this skill
- Default path
- Capability catalog
- What Cratis pipelines provide
- Done when
- What breaks

## How governed release works

Governed release matches evidence to the consequences of shipping and grants
no authority itself. A reviewed git commit identifies direct source; compiled
or assembled bytes need separate evidence tying them to what was reviewed.

Use observations of the exact artifact, not predictions based on a build or
fixture. No stage can vouch for itself: consume only records that already
existed, and write each receipt when its own stage completes. Approval,
publication, promotion and support are separate decisions.

Published versions are effectively immutable. Recovery rolls forward; moving
pointers can be restored separately. Test whether consumers can regain their
prior version and keep their project context before claiming they can safely
adopt a release.

## When to use this skill

Use it before a release whose claim goes beyond "merged and published": a first
public or preview version, a support statement, promotion to a wider channel, a
new distribution channel, recovery after a bad publish, or a question about
whether checksums, an SBOM or attestations are warranted.

This method has no application SDK or language references; use the release
pipeline and artifact-specific verification below for any project language.

Use another skill for the neighbouring work:

- `cratis-platform-prepare-release-pr` - label and release note for an ordinary
  release, and why a merged change has not released yet.
- `cratis-commits-and-pull-requests` - release-label rules for any pull request.
- `cratis-engineering-release-trains` - assembling branches into one candidate
  and folding superseded pull requests.
- `cratis-ci-pipeline-performance` - making a publish workflow faster.
- `cratis-release-notes` - repairing a published release or a failed Publish
  run, migration guidance and announcements.

## Default path

1. **Classify what ships and choose the lowest tier for the intended claim.**
   For direct git-ref source, record and review the exact commit; don't generate
   package receipts. Claims about installs or behavior still need observation.
2. **Gather preflight evidence and land it on the protected base.** For a
   governed publish, build and inspect the exact candidate, record the recovery
   disposition, and land the required prepublication evidence, approvals and
   control attestations before freezing. A request cannot grant, weaken or
   introduce its own prerequisites. Candidate review stops before publication.
3. **Freeze preflight and request publication.** Bind the source revision,
   candidate digest and prerequisite set in a snapshot that excludes the
   request itself. Append one request per version and artifact, citing the
   preflight digest. Never rewrite or reuse a request.
4. **Obtain named review and merge.** Bind authorization to the request,
   reviewed head and exact protected-base parent of the true merge commit, so
   unrelated changes cannot land ahead of it. If the head or base moves,
   revalidate preflight and obtain fresh approval before merging; do not merge
   a stale request. Use one release label; `major` requires explicit human
   approval of the break and version, and a human merge.
5. **Publish, then verify and record.** Fetch the exact version from the consumer
   location and match its digest to the approved candidate (for direct source,
   match the resolved revision). Stop on a mismatch. For compiled or assembled
   artifacts, record the identity, digest and verified supply-chain receipts.
   Publication by itself establishes availability, not lifecycle or support.
6. **Exercise the published artifact for the claim.** For preview or support,
   run the [install cycle](references/lifecycle-phases.md) from the published
   location. For a first release, record update and rollback as blocked if
   there is no predecessor; exercise uninstall and restoration to the clean
   baseline instead. Do not claim rollback or a complete lifecycle pass.
7. **Widen the channel only when requested and authorized.** Require the
   applicable lifecycle evidence and a passing real-consumer canary on the
   exact published artifact before promotion; record promotion separately. To
   claim support, also require the governed-support evidence and a separate
   named human approval of that exact release. If a gate is missing or fails,
   report what was observed and what is missing; stop at the claim earned.

Example (names are illustrative): `orders-client` 0.4.0 passed static
validation and an install smoke on a local host. Say "0.4.0 is published and
available, install-tested locally; no real-consumer canary yet, so not promoted
and not supported" - not "0.4.0 is released and supported".

## Capability catalog

### Artifact classes

- **Compiled package or image** (NuGet, npm, Maven, Hex, container image,
  installer, native binary) - opaque bytes built where the consumer cannot look;
  earns full receipts.
- **Pipeline-generated or bundled tree** (archives, bundles, generated adapter or
  distribution trees) - bytes that exist in no reviewed source tree; earns full
  receipts, even when hosts then fetch the tree from a git ref.
- **Source read from a git ref** (rules, skills, templates a host clones) - the
  reviewed diff is the artifact; review and versioning only. A checksum file, an
  SBOM of markdown or a signed attestation before a folder may be read adds
  process, not a guarantee; say so instead of performing it.

### Assurance tiers

- **Candidate review** - internal, unpublished build. Claim: builds
  deterministically from an immutable revision and contains nothing it should
  not. Needs deterministic regeneration, static contract and schema validation,
  secret and path scanning, and an inventory digest. Never installed by a
  consumer or described as available.
- **Preview** - published and explicitly low-commitment. Claim: a
  consumer can install, use and get back out. Adds independent human review and
  a published-artifact lifecycle smoke. On a first release without a predecessor,
  disclose the limited evidence instead of claiming rollback. May be withdrawn
  or break; never called supported.
- **Governed support** - a consumer may depend on it. Adds the full lifecycle on
  a real host, control attestations, a real-consumer canary, a recorded recovery
  disposition and a named human approval of that exact released artifact.
- **Graduation** - changes what has been observed, not the artifact's format.
  Re-run the evidence for the exact released version; observations of an earlier
  build do not transfer.

### Evidence ladder

Each rung names an observation someone made; claim the highest rung observed.

1. **documented** - the behavior is written down.
2. **generated** - the artifact is produced deterministically.
3. **statically validated** - schemas, contracts and scans pass on it.
4. **install-tested** - it installs into a real host.
5. **behavior-tested** - discovered, right on a positive case, correctly refuses
   a negative case.
6. **lifecycle-tested** - every lifecycle phase passes on that exact artifact.
7. **release-tested** - the released artifact, not a local build of the same
   commit, passed a canary.
8. **supported** - a named human approved that exact released artifact.

### Observations and outcomes

- **synthetic** - fixture, simulator or mocked host; caps at statically
  validated and never satisfies an execution requirement.
- **local** - a real host on a developer machine.
- **hosted** - a real host in CI or a managed runner.
- **real-consumer** - a real dependent using the published artifact; the only
  class that counts as canary evidence.
- **pass** / **fail** - the phase ran and the result is recorded.
- **blocked** - required host missing or version-mismatched; record what was
  required and what was available. Never a silent skip, and supplies no
  execution evidence.

### Receipts

For compiled or assembled artifacts, verify the receipts required by the
claim. Different artifacts expose different evidence; missing evidence means
adding a gate or lowering the claim, not assuming the pipeline supplied it.

- **Checksums** - the downloaded bytes are the built bytes.
- **Build attestation** - which build, source revision and workflow produced the
  bytes. Prefer registry-native attestations where offered. OIDC gives the
  publisher short-lived credentials; it does not by itself attest to the build.
- **SBOM** - what is inside, so "are we affected?" by a downstream vulnerability
  is answerable.
- **Signature** - binds a digest to a publisher identity; the consumer checks it
  against the publishers it allows.
- **Publication receipt** - identity, digest and the receipts above, written
  after publishing; never a prepublication prerequisite.
- **Canary receipt** - the released artifact worked for a real consumer.
- **Promotion receipt** - the audience was widened after, and because of, the
  canary it cites.
- **Recovery disposition** - written before publication: what can and cannot be
  undone.
- **Support approval** - a named human accepting responsibility for that exact
  released artifact.

### Control attestations

Automation that would use a control does not prove the control is configured.
Bind each claimed control to:

- **subject** - exact repository, branch, workflow, environment, package or
  publisher account.
- **observer and authority** - who observed it, with what right to see it.
- **observed at** and **valid until** - when, and for how long the observation
  holds.
- **revocation** - where revocation would show, and when it was last checked.
  Without expiry and a revocation check, the attestation is a screenshot.

Controls worth attesting for a publishing pipeline:

- Protected default branch with required status checks.
- A release-specific required status.
- Protected publication environment, and whether a human independently approves it.
- Repository-scoped publishing credentials.
- Exact package-name ownership in the registry.
- Exact trusted-publisher registration.

### Release intent

A label is an input to the label-driven pipeline, not authority by itself;
confirm the repository's workflow and the authorized scope. Label definitions
live in `cratis-commits-and-pull-requests`; `no-release` is a decision, not an
omission.

- **Outward-facing effect, not file location** - a test-only change under a
  source folder ships nothing; a one-line behavior change to a shipped package
  ships. Installed Cratis AI corpus changes are product changes.
- **Never default to `patch`** - an unneeded release burns a version and buries
  the releases that matter. An unlabeled pull request stays an error.
- **Group related small work** - the pull request is the release boundary.
- **Folded pull requests** - one left open is marked merged when the candidate
  merges. Where the repository releases on pull-request close, that fires its
  own release under its own label: relabel it `no-release` first, or close it as
  `cratis-engineering-release-trains` directs.

### Recovery dispositions

- **Before publication** - abandon the candidate and close or remove unused
  draft release state only with authority and after checking it never shipped;
  preserve the evidence.
- **After publication** - registry versions are effectively immutable. Roll
  forward with a corrected version; if authorized and a known-good predecessor
  exists, restore the affected moving pointer. Never call that a rollback of
  the immutable published version.
- **Git-ref source** - recovery is a revert merged to the branch hosts read;
  consumers pinned to a ref move to a known-good ref.
- **Withdrawal** - mark the mistaken version and communicate the corrected
  version or pin; deleting a GitHub release or tag does not withdraw registry
  artifacts. Prefer npm deprecation and authorized dist-tag recovery to
  destructive unpublish. Check current npm policy and the exact version's
  eligibility before withdrawing: after 72 hours, eligibility requires no
  public npm dependents, fewer than 300 downloads in the last week, and a
  single owner or maintainer.
- **npm lower-version publish** - with a higher stable, non-deprecated version
  present, npm refuses to apply `latest` implicitly. Provide an explicit tag;
  use `--tag latest` only if that is the authorized target. To recover a pointer
  to an existing version, move the dist-tag rather than republishing it.
- **First release** - if no known-good version exists, don't invent a rollback
  target; test removal and restoration of the pre-install state and record the
  authorized way to stop distribution or roll forward.
- **Automatic rollback** - claim it only where implemented and canaried;
  otherwise record it as disabled and name the manual procedure.
- **Failed intermediate state** - keep it for inspection rather than deleting
  the evidence.
- **Consumer terms** - which exact version to pin, and what it does not have.

### Claim vocabulary

- **available** / **published** - a consumer can obtain it; nothing more.
- **preview** - available, low commitment, may be withdrawn or break.
- **submitted** / **listed** - a marketplace submission is not a listing; a
  listing is not support.
- **statically validated**, **install-tested**, **lifecycle-tested**,
  **release-tested** - exactly the ladder rung observed, never the next one.
- **promoted** - audience widened on canary evidence.
- **supported** - named human approval of that exact released artifact.
- Automation that could produce a receipt has not produced one.

## What Cratis pipelines provide

Confirm the repository's trigger, decisions and publish jobs. See
[release decisions and prereleases](references/release-decisions.md) when
planning a Publish run, and [artifact verification](references/artifact-verification.md)
when checking what the consumer can obtain and verify.

- **Single-PR release** - the default; one merged PR determines the bump, and
  workflow triggers and path filters determine whether the action runs at all.
- **Batch** - opt in for a release window; use a schedule and shared publish
  queue. A pending major blocks hotfix automation; require human authority for
  a major in any mode.
- **PR prerelease** - validate an authorized candidate in an isolated or shared
  prerelease channel, not as proof about a public release.
- **Registry packages, release assets and images** - check each artifact's
  distinct evidence and exact published identity; a successful release
  decision cannot prove any of the publishing jobs ran.
- **Real-consumer canary** - exercise the exact published artifact in an actual
  downstream project. Use a dependency-update PR if you can verify the
  resolved version and exact-head downstream checks.
- **Cratis AI corpus** - test the exact clean source checkout, not the floating
  default branch. Install and update can migrate project instructions; check
  conflicts and project context. Use `cratis ai test --install-only` if no
  harness may run.
- **Public plugin distribution** - verify the tagged, generated tree against
  its checksums. It is available for evaluation, not supported by publication.

### Release-action inputs

- `github-token` - override the workflow token when the API needs a different authorized identity.
- `version` - force an explicitly approved semantic version instead of deriving it from labels or a batch.
- `release-notes` - supply the notes for an explicit version, especially when recovering a PR-triggered release.
- `tag-prefix` - change how the version forms the Git tag when the project has another convention.
- `major-labels` - map comma-separated labels for breaking changes when overriding the convention.
- `minor-labels` - map comma-separated labels for additive changes when overriding the convention.
- `patch-labels` - map comma-separated labels for fixes when overriding the convention.
- `no-release-labels` - map comma-separated labels for intentionally non-publishing merges when overriding the convention.
- `release-window` - set positive minutes to batch pending merges instead of releasing per PR.
- `hotfix-labels` - map comma-separated labels that bypass the batch wait when no major blocks it.
- `close-resolved-issues` - set to false to omit issue closure; enabled closure needs `issues: write` and a note bullet ending in `(#n)`.
- `defer-release` - set to true so the post stage creates nothing; pass the `release-decision` output to `Cratis/release-action/finalize`.

### Release-action outputs

- `should-publish` - gate the publish jobs on `true`, then confirm what actually shipped.
- `version` - use the selected semantic version to build and name the artifacts.
- `tag` - use the selected Git tag, including its prefix, when checking the release or attaching assets.
- `prerelease` - keep prerelease artifacts off stable pointers; this output alone does not imply a GitHub release exists.
- `isolated-for-pull-request` - distinguish PR-specific versions from shared channels before cleanup.
- `previous-version` - identify the version the bump started from when present; verify separately that it is safe to recover to.
- `pull-requests` - inspect the comma-separated included PRs in a batch; unset in single-PR mode.
- `reason` - distinguish publication intent, expected no-op and failure; see Decision reasons in the release decisions reference.

## Done when

- The artifact is classified, and the ceremony matches the class.
- The tier is the lowest that supports the intended claim.
- Every phase result is pass, fail or blocked; no silent skips.
- No synthetic observation counts as install, behavior, lifecycle or canary
  evidence.
- Preview and support observations use the published artifact, including
  project-context preservation and exact-version rollback. For a first release,
  record what was blocked and what baseline restoration actually proved.
- The artifact matches the approved digest or revision; receipts substantiate
  the claim without adding generated package receipts to direct git-ref source.
- Every claimed control has an attestation with subject, observer, validity and
  a revocation check.
- The append-only request references the frozen preflight digest; named review
  binds the reviewed head and base parent. No record was rewritten or backdated.
- A real-consumer canary passed before promotion.
- The recovery disposition exists and claims no rollback of an immutable
  version.
- Nothing is called supported without a named approval of that exact released
  artifact.

## What breaks

- **Package ceremony on git-ref source** - receipts that guarantee nothing, and
  a ritual that stops meaning anything.
- **A local build of the release commit as release evidence** - the released
  bytes were never observed.
- **A fixture canary** - proves the pipeline, not the release.
- **A promotion or publication receipt written early** - the evidence is
  circular.
- **"Rolled back" for a published version** - consumers pin a version that
  still exists and still breaks.
- **An auto-approved environment counted as a human gate** - the control was
  never there.
- **A folded pull request keeping its release label** - a second release fires
  under the wrong version.
- **"Merged" reported as "released"** - a batch window, a missing label or a
  skipped publish job shipped nothing; read the run's release decision.

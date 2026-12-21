# Published artifact verification

Use the exact consumer location and version for each artifact, not a build
output or a moving pointer. Resolve the identity, compare with the approved
candidate digest, then check available receipts. A matching sidecar confirms
bytes against the named digest, not the publisher's identity or authority.
A successful job or an existing registry record does not by itself establish
what was published. If a release is partial or mismatched, preserve the
observations and stop before promotion.

## Evidence by artifact

- **NuGet** - verify the exact package from the intended feed. A workflow using trusted publishing gets a temporary publishing credential; its login is not a consumer-verifiable build attestation.
- **npm** - verify the exact tarball and, when present, its registry provenance attestation. npm's supported public trusted publishing path can produce that attestation; do not infer it from OIDC configuration alone. Check the intended dist-tag separately from the tarball.
- **Maven Central** - check the exact coordinates and verify published signatures against the intended signing key. Chronicle's `io.cratis:chronicle-contracts` and the Chronicle Kotlin client `io.cratis:chronicle` sign their publications. The contracts publish flow skips versions already present on Central; verify the existing artifacts, not just the skip result.
- **GitHub release bundles** - when provided, verify `.sha256` or `SHA256SUMS` against the downloaded files. Check whether the pipeline verifies the remote asset, not just its local copy. A provenance metadata file can name the input revision without being a signed attestation.
- **Cratis CLI native tarballs** - match the platform archive to the SHA-256 in the Homebrew formula for that exact version. The GitHub release upload contains the tarballs, not checksum sidecars.
- **Container images** - verify the expected tag, digest and required platform manifests. Chronicle checks its released Docker tags; its stable channels also move `latest` and variant-specific pointers. Pin the digest for an immutable consumer reference.
- **Public Cratis AI plugin distribution** - verify its generated tree at the exact tag against `SHA256SUMS` and inspect the provenance metadata. Its evaluation distribution is available, not supported.

## Product verification gates

**Cratis AI.** The release-confirmation job checks that the exact GitHub release
exists after release-action's post stage and before publish jobs can start.
The final gate rejects a determined release that published nothing or a mismatch in publish-job
results for the `Cratis.AI` NuGet package and `@cratis/ai` npm package. Confirm
both exact versions at their registries; neither passing release creation nor
one package's presence proves the pair shipped. Check the required
agent-harness and Decision Engine images and Screenplay session bundle. The
bundle job downloads the published ZIP and checksum, verifies the checksum
and checks the bundled version. Use the exact release, not the latest URL.

**Chronicle Python contracts.** Mainline PyPI publication is disabled. The
manual release-asset flow builds the wheel and source distribution from the
exact published stable tag, verifies checksums, and smoke-tests the wheel in
a clean environment. Attachment requires an explicit request from `main`;
it does not overwrite and rechecks the remote asset digests after upload.
Consumers use the release assets and `SHA256SUMS`; these are protocol
contracts, not a Python application SDK or proof of PyPI publication.

Do not infer branch protection, registry ownership or human deployment approval
from the workflow definition. Observe the configured controls separately. An
auto-approved environment is not an independent human gate.

## Cratis AI source delivery

`cratis ai install` and `update` use the current corpus default branch unless
`--source` or `CRATIS_AI_SOURCE` specifies a local source. A local path is not a
pin: the CLI reads working-tree files while recording Git HEAD (or a directory
timestamp if HEAD is unavailable). Resolve the published ref to its exact
commit and use a clean checkout with no local files affecting resolution.
Verify the commit and cleanliness before each run; use the same checkout for
install, status comparison and conformance testing of that candidate.

- **Install and update** - preview with `--dry-run` before writing. The managed manifest records ownership; inspect path, harness integration and MCP conflicts before proceeding. Install or update can migrate project instructions into an index and concern files. Review the plan and compare the meaning and discovery of project instructions after applying it; do not assume byte-for-byte preservation.
- **Status** - compare installed and offered revisions and check drift. A nonzero result on modified managed state is a conflict signal, not authority to overwrite it.
- **Rollback and uninstall** - update from a clean checkout of the known-good commit to roll back. Uninstall removes managed content; changed managed files are conflicts unless `--force` is authorized. Force is not a remedy for unowned paths or unrelated integration conflicts. Recheck project-owned instructions and settings after either operation.
- **Conformance** - use `cratis ai test --source <clean-checkout> --install-only` when no real harness may execute. Without `--install-only`, invoking the test command can select real harness adapters and start sessions that may spend model quota. Inspect phase results: an install check, a skip or a fixture pass alone does not prove a real host read or followed the instructions.

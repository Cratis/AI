---
title: Kubernetes worker scheduling
description: Batch packing and autoscaler eviction protection for Kubernetes workers.
---

<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

`KubernetesWorkerRuntime` uses `WorkerRuntimeOptions.NodePoolWorkload` to select nodes
with the matching `workload` label and tolerate the matching `NoSchedule` taint.
An omitted, null, empty, or whitespace value leaves node placement unrestricted.

## Worker priority

Set `Cratis:AI:ContainerRuntime:PriorityClassName` to the name of a Kubernetes
`PriorityClass` to set `spec.template.spec.priorityClassName` on worker Jobs.
The optional `WorkerRuntimeOptions.PriorityClassName` string defaults to null;
null, empty, and whitespace values omit the field, preserving cluster defaults.
The cluster owner provisions the cluster-scoped class. The runtime passes the
name through without checking that the class exists. Docker ignores this setting.

## Batch packing

Only the exact value `batch` enables packing. Worker pods prefer nodes hosting either:

- Pods labeled `actions-ephemeral-runner=True`.
- Pods labeled `app.kubernetes.io/managed-by=cratis-ai-agents`.

Each alternative is a separate preferred pod-affinity term with weight 100 and
`kubernetes.io/hostname` topology. An empty `namespaceSelector: {}` matches all
namespaces, so runners and workers do not need to share a namespace. This selector
behavior is stable in Kubernetes 1.24 and later; see
[Kubernetes inter-pod affinity namespace selection](https://kubernetes.io/docs/concepts/scheduling-eviction/assign-pod-node/#namespace-selector).

Batch workers omit the soft topology-spread constraint that would counteract packing.
Other pools, including `compute` and `data`, retain the existing soft spread and gain
no packing affinity. Resource requests, limits, node selectors, and tolerations still
apply. Packing is a preference, not a requirement: the first worker can start without
an existing matching pod, and capacity can place subsequent workers elsewhere.

## Worker sizes

`WorkerJob.Size` defaults to `Standard`. Under `Cratis:AI:ContainerRuntime`, set
standard resource requests and limits at the top level, and use the `Light` and
`Heavy` sections to override them for those sizes. Each resource (CPU, memory,
and ephemeral storage) resolves its request and limit separately:

- If you set neither, the resource inherits both standard values.
- If you set both, the worker uses both values. The request must not exceed the limit.
- If you set only a request, a heavy worker inherits the standard limit and raises
  it to the request if needed. A light worker uses the request as its limit instead
  of inheriting the standard limit.
- If you set only a limit, the worker inherits the standard request and lowers it
  to the limit if needed.

Set Light limits explicitly if your light workers need more headroom than they request.

The host validates resource quantities and explicit request/limit pairs at
startup. For example, setting `Heavy:MemoryRequest` to `8Gi` and
`Heavy:MemoryLimit` to `4Gi` fails startup with an error naming both keys. Docker
ignores worker sizes, but runs the same startup validation so local runs catch
contradictory configuration too.

Set `Cratis:AI:ContainerRuntime:MaximumHeavyWorkers` to a positive integer to cap
unfinished heavy worker pods in the Kubernetes worker namespace. The cap is off
by default. At the cap, the runtime returns `RefusedByCluster` without launching
another heavy worker, so the caller leaves the work scheduled and retries. This
is best effort: concurrent launches can exceed the cap before their pods appear.
Docker does not enforce the cap.

## Scoped worker cache access

Set `WorkerJob.Cache` to a `WorkerCacheAccess` selecting one memory key and the
repository mirrors the job needs. A null request mounts no repository or memory
cache, even when `RepositoryCachePath` and `RepositoryCacheClaimName` are
configured. The runtime mounts only the selected mirrors read-only and
`<cache>/.agent-memory/<key>` read-write. No mount covers the cache root or the `.agent-memory` parent.

`MemoryKey` is exactly `v1-` followed by 64 lowercase hexadecimal characters.
The consumer derives this opaque key from its identity context. `Repositories`
is an `IReadOnlyList<WorkerCacheRepository>`: each entry has `CloneUrl` and
`MirrorPath`. `CloneUrl` must be a well-formed absolute HTTPS URL without user
information, query, fragment, whitespace or control characters. `MirrorPath` is
the consumer-selected relative mirror path (for example,
`git.example/owner/team/repo.git`), not a path inferred from the URL. The list
contains at most 256 entries; each mirror path is at most 512 characters. Slash-separated
segments contain only ASCII letters, digits, dots, underscores and hyphens, cannot
start with a dot, and cannot be empty. The last segment must have a nonempty name
ending in `.git`. Absolute paths, traversal, backslashes, control characters and
nested repository paths are invalid. Duplicate clone URLs or mirror paths are
refused using ordinal comparison; an empty list selects memory only. URL spelling
is preserved, including case, trailing slash and `.git` suffix.

The runtime sets `DIRECT_MEMORY_PATH` to
`<cache>/.agent-memory/<key>/memory.jsonl` and the configured cache environment
variable to `<cache>`. It also sets `CRATIS_WORKER_REPOSITORY_MIRRORS` to one line
per repository: `<CloneUrl>\t<container mount path>` (a literal tab, newline-separated).
The entrypoint selects a mirror only for an ordinal, exact clone-URL match to that
mapping. No match, an empty mapping or an invalid bare mirror uses a full network
clone, without guessing other paths. It always removes caller-supplied
`DIRECT_MEMORY_PATH`, `DIRECT_REPOSITORY_CACHE`, `CRATIS_WORKER_REPOSITORY_MIRRORS`
and the configured cache variable, case-insensitively. Worker secrets also reject
these and all runtime-owned/execution environment names with a clear error, before
runtime resources are created.
Malformed requests return `WorkerLaunchOutcome.InvalidCache` before engine or
cluster resources are created; fix the job rather than retrying it unchanged.
Direct calls to the pure specification builders throw `ArgumentException` instead.

### Provisioning and ownership

For Kubernetes, configure a claim supporting read-write worker attachment
(`ReadWriteMany` for concurrent workers across nodes). The runtime attaches one
claim with per-directory `subPath` mounts. Only the memory-key mount is writable;
previous whole-claim read-only mounts did not provide persistent writable memory.
Pre-create its directory with ownership or group permissions allowing uid/gid 1655
to write, accounting for `fsGroup` and the NFS export's permission rules. A
kubelet-created directory may be root-owned and not writable by the worker.
Only list mirrors already cached. Before the worker starts, a non-root init
container using the same image mounts the PVC root read-only, with no worker
secrets and only a minimal environment. It checks every selected memory and mirror
component is a real directory, not a symlink, with its canonical path equal to the
expected path. Any missing directory or mismatch refuses startup. The image must
provide `/bin/sh` and `realpath`. Null cache requests add no verifier. Worker
mounts remain memory read-write and mirrors read-only. An existing empty or invalid
mirror uses the normal network clone path. Protect ancestors from untrusted writers
throughout pod startup; the verifier is not a lock on the PVC. Target-cluster
subPath behavior and NFS write permissions require deployment checks.

Docker checks descendants of the trusted configured cache root for symlinks,
reparse points and non-directories before contacting Docker and again after image
pulling, immediately before container creation. The fresh check supplies the bind
paths used for creation. The root itself may be a symlink. Missing mirrors are omitted
and clone normally. Docker creates a missing memory leaf with Unix mode `0770`
without changing existing ownership or parent permissions; operators must still
provide the worker's group access. Unsuitable paths or creation failures return
`InvalidCache`. Trusted cache writers must keep descendants stable during launch:
these checks do not eliminate Docker's check-to-bind window.

Legacy `.agent-memory/<owner>` directories are never mounted, migrated or deleted
by this runtime. Back them up and retire them as a separate operator action.

### Restricted and host-prepared jobs

Presence of `DIRECT_REPOSITORY_CHECKOUTS`, including an empty contract, suppresses
all cache and memory mounts and their environment values. Host-prepared jobs also
mount no cache. These modes retain their minimal filesystem exposure; memory stays
session-local through the entrypoint's temporary-file fallback. Invalid cache
requests are still refused. Checkout-contract validation remains the entrypoint's
responsibility.

### Upgrade

Consumers relying on implicit whole-volume mounts must now set `WorkerJob.Cache`;
there is no environment-variable fallback. The coordinated Direct package-pin
upgrade must supply the key and mirror list for every cache-enabled job. Upgrade
the runtime package and harness images together so both use the scoped contract.
See [the scoped cache decision](decisions/0021-worker-cache-scoped-mounts.md).

## Public package seed (Docker only)

`Cratis:AI:ContainerRuntime:DockerPublicPackageSeedGeneration` is a host setting,
off when null or empty. Choose a fresh nonzero lowercase GUID in 32-character
`N` format. On the same dedicated Linux Docker daemon used by the runtime, the
operator provisions `cratis-ai-public-package-seed-<generation>` with the local
driver and scope, no driver options, and label
`io.cratis.ai.public-package-seed.v1=<generation>`. Use only bounded, reviewed
public content; check readability for the worker identity before enabling. Keep
writers off the seed during service and never store job results or private caches
there. The label does not authenticate content or protect against daemon users.
Do not share the daemon with other enrollments, tenants or CI.

Eligible workers get the volume at `/run/cratis-package-seed`, read-only and with
Docker image copy-up disabled. Jobs with a restricted checkout key, a host-prepared
workspace, a workspace-mode marker, or active scoped cache binds are ineligible.
Kubernetes and package managers are unchanged; trusted worker images must reserve
the path and consumers decide how to use its contents.

If the seed is absent, invalid or unreadable to the runtime before container
creation, the job launches without it. Docker can implicitly create a missing
named volume during container creation; the runtime checks the metadata again
before starting the worker or delivering secrets. A failed second check removes
the created container without retrying the launch. The runtime does not provision,
repair or delete named volumes. An unexpected unlabelled volume is an operator
incident; never adopt a name collision or reuse a retired generation.

To rotate or remove a seed, pause admissions, retire the selection in every
launcher, drain pending or ambiguous creates and seeders, and serialize lifecycle
changes. Verify the identity on that daemon and check all container references,
including created, stopped and unrelated containers. Defer if there are any
holders or uncertainty. Remove only the exact name without force or prune;
Docker's in-use refusal is a final guard, not a substitute for quiescing launches.
Leave the option off if that lifecycle cannot be guaranteed.

## Host-prepared workspaces (Docker only)

A host that already owns a checkout can launch a Docker worker without a clone or
push. Configure a trusted, existing absolute root at
`Cratis:AI:ContainerRuntime:HostWorkspaceRoot`, then set these job environment values:

```text
CRATIS_WORKSPACE_MODE=host-prepared
CRATIS_WORKSPACE_HOST_PATH=/srv/workspaces/job-123
```

`job-123` must already be a readable, writable git work-tree root that is a **direct
child** of the configured root (for example `/srv/workspaces`). The runtime checks the
host path before contacting Docker, binds the tree read-write at `/workspace`, then
overlays its `.git` entry read-only at `/workspace/.git`. The entry must exist directly
in the workspace and must not be a symlink. A gitfile pointing outside the workspace
is unsupported and refused. Internal gitfiles must use relative gitdir paths without
traversal or symlinks; absolute host paths cannot follow the `/workspace` remapping.
Their metadata's top-level subtree is also mounted read-only, preventing writable
ancestors from redirecting the gitfile. In either layout, an existing `<gitdir>/commondir`
file and its target must not be symlinks, and its relative target must stay inside the
already read-only metadata subtree. Absolute pointers, traversal and symlink segments
are refused under the same rules as gitdir pointers; no additional bind is added.
The runtime removes the host-only path from the container environment and sets
`CRATIS_WORKSPACE_PATH=/workspace`.

**Results are uncommitted working-tree changes; the host collects them.** The entrypoint
validates the mounted checkout and registers it in the container's global safe-directory
configuration, but never commits, stages, writes refs or changes repository configuration.
It does not clone, fetch, create a branch, attach repository credentials, or push.
Repository cache mounts and their environment variables are suppressed in this mode.
The host remains responsible for the checkout, the worker's capabilities and its changes.

The read-only metadata overlay prevents a worker from changing host git configuration,
hooks, common-directory pointers or submodule gitdirs. As defense in depth, the host must
still read results using hardened git: `-c core.fsmonitor=false -c core.hooksPath=/dev/null`,
**no host `safe.directory` trust of the workspace** (including wildcards), and **no submodule
recursion**. Worktree content such as `.gitattributes` is still writable. For example,
collect a diff as the checkout's host owner, without optional index writes, external diff
commands, text conversion or submodule inspection:

```sh
git --no-optional-locks -c core.fsmonitor=false -c core.hooksPath=/dev/null \
    -C /srv/workspaces/job-123 diff --no-ext-diff --no-textconv --ignore-submodules=all
```

Do not bypass an ownership refusal by trusting the checkout on the host. The
entrypoint's safe-directory registration applies only inside the container.

Unset or empty `CRATIS_WORKSPACE_MODE` keeps the existing clone workflow. Only the
exact lowercase value `host-prepared` opts in; other non-empty values are errors,
including `clone`, `true`, `1`, mixed case and whitespace. The trusted root is never
inferred: unset, empty, relative or nonexistent roots refuse host-prepared launches.
Workspaces must be direct children (a relative path of exactly one segment), not the
root itself, a nested directory, or a sibling with the same prefix. Relative paths, traversal (`.`/`..`), empty path segments, trailing
separators, newlines, colons, commas, and symlinks/reparse points below the trusted
root are rejected. The container also rejects symlinks in the mounted path's ancestors.
The host must keep the root and its descendants stable between validation and mount;
validation cannot prevent an administrator from swapping a directory or its `.git`
entry afterward. The trusted root's immediate children must remain host-owned; a
running worker must not be able to replace them.

Host-prepared mode refuses these repository inputs in either environment or secrets,
**even when their value is empty**: `GITHUB_TOKEN`, `GH_TOKEN`, `DIRECT_PUSH_TOKEN_URL`,
`DIRECT_CLONE_CREDENTIALS`, `DIRECT_REPOSITORY_URL`, `DIRECT_REPOSITORY_URLS`,
`DIRECT_REPOSITORY_CHECKOUTS`, `DIRECT_REPOSITORY_CACHE`, `DIRECT_BRANCH`, and
`DIRECT_FETCH_BRANCHES`. Provider credentials such as `COPILOT_GITHUB_TOKEN` remain allowed. It cannot be
combined with `DIRECT_RUN_MODE=bundle-diff`. Invalid jobs return
`WorkerLaunchOutcome.InvalidWorkspace` without creating or removing engine resources;
the caller must fix the job, not retry it. Kubernetes refuses this mode before
contacting the cluster: use a PVC-specific design rather than a node-local bind.

## Non-interactive git and deadlines

Workers disable terminal and askpass prompts, credential-manager interaction and
interactive SSH (`BatchMode=yes`), including inherited overrides. Missing/rejected
repository credentials fail with a `[git-auth]` detail instead of waiting for input.
Git HTTP transfers also use a low-speed floor of 1000 bytes/second for 60 seconds.

Every harness clone, fetch and `ls-remote` is bounded by GNU `timeout` (provided by
`coreutils` in the worker image), with a 10-second kill-after grace period. Set
`CRATIS_GIT_DEADLINE_SECONDS` to an integer from 1 through 3600; unset or empty defaults
to 600 seconds. Invalid values or a missing timeout binary fail immediately with
`[git-config]`. A deadline expiry returns a `[git-timeout]` failure detail naming the
command, safe repository URL, duration and override variable. URL userinfo is removed
from these details and git diagnostics. An ordinary cache refresh failure still falls
back to the cached HEAD; a timed-out refresh is a terminal failure, not a cache hit.
Exit 137 alone is not evidence of a deadline: it is classified as a timeout only when
the elapsed wall time has reached the deadline; an earlier kill remains a non-timeout
git failure. No push deadline is added by this setting.

## Branches and Direct tools

The agent never receives a provider credential: `GITHUB_TOKEN` and `GH_TOKEN` stay with
the harness. Agents use git locally only, and the harness prepares every branch a run needs.
Anything else the agent needs from the outside world goes through tools Direct exposes.

- **`DIRECT_BRANCH`**: when the branch already exists on the remote, the checkout starts
  from it, so the harness's push (never forced) fast-forwards it and updates its open pull
  request. Otherwise the branch starts from the default branch. The harness pushes only
  when the agent committed something new.
- **`DIRECT_FETCH_BRANCHES`**: optional, space-separated branch names to fetch for local
  use, each into `refs/remotes/origin/<name>`. A name ending in `*` is a prefix pattern,
  for example `release/*`. The remote's default branch is always fetched into
  `refs/remotes/origin/<default>` as well, so `git merge origin/<default>` works. A name
  a repository does not have is logged and skipped. A name git refuses as a branch fails
  the run with `[git-config]`. Host-prepared, bundle-diff and restricted
  (`DIRECT_REPOSITORY_CHECKOUTS`) jobs refuse the variable, even when it is empty.
- **`DIRECT_TOOLS_MCP_URL`**: optional `http`/`https` MCP endpoint for the Direct tools
  scoped to this unit of work. The harness adds it as MCP server `direct_tools` for
  Claude Code in every mode, and for Copilot and Pi in every mode except bundle-diff. The
  credential bridge sends `DIRECT_CALLBACK_TOKEN` as `Authorization: Bearer`. The token
  stays in a private credential file and never appears in the client configuration or on
  a command line. Any other scheme, or a missing callback token, fails the run.

## Credential delivery

Credentials reach the worker as a file at `/run/agent-secrets/secrets.env`, never as
environment variables on the container specification. The entrypoint loads the file and
deletes it before it starts the agent, because the agent runs as the same user and could
otherwise read it. Both runtimes therefore deliver onto memory the worker can write to:

- **Docker** copies the file onto a tmpfs after the container starts.
- **Kubernetes** mounts the `Secret` only in the init container `deliver-worker-secrets`,
  which copies its files to an in-memory `emptyDir` of at most 16 MiB. The worker mounts
  that volume and never the `Secret`. The init container uses the worker image and
  declares the worker's own resources, so it reserves nothing more and a namespace quota
  that requires resources still admits it. If it fails, the worker does not start.

The prompt and configuration files stay in the directory for the session. An entrypoint
that cannot delete the credentials file logs a warning and continues. The files that
third-party tools authenticate with, such as the Exa and Context7 keys, also stay.

The callback token never reaches a file. It reports the run's outcome and fetches the token
that pushes the branch, so the agent must not hold it. A broker process inside the container
keeps it and listens on the loopback interface. The agent's `direct_tools` and
`report_progress` servers call the broker without a credential, and it forwards exactly two
addresses: `DIRECT_TOOLS_MCP_URL` and `DIRECT_PROGRESS_URL`. Anything else is answered 404.

When the session ends, the entrypoint stops the broker and every process the session left
running, and only then fetches the push token. It pushes from an empty repository of its own
that borrows the checkout's objects, so no hook, credential helper, URL rewrite or other
configuration in the checkout or the agent's home runs while the token is in use. A repository
that relies on a client-side `pre-push` hook, including Git LFS uploads, does not get it here.

The agent and the entrypoint run as the same user. On a node whose `kernel.yama.ptrace_scope` is
`0`, a process may read another one's memory, which this does not prevent. Set it to `1` or
higher on nodes that run workers. The protection also needs the entrypoint to be the container's
first process, and the credentials to arrive as the file described here. The entrypoint refuses to
start when it is not the first process, or when it cannot delete that file after loading it, for
example because the `Secret` itself is mounted read-only. Do not add an init process
or a shared process namespace, and do not set `DIRECT_CALLBACK_TOKEN` on the container.

## Verification after the final push

When a session finishes, the harness pushes what it committed and then runs the
repository's own delivery verifier, `.cratis/ai/hooks/scripts/cratis-verify-delivery.mjs`.
The `completed` callback follows, with one entry for each repository it pushed:

```json
{
  "verification": [
    { "repository": "https://github.com/owner/name.git", "commit": "<full commit hash>", "status": "verified" }
  ]
}
```

| Status | Meaning |
| --- | --- |
| `verified` | The quality gates passed for exactly that commit. |
| `failed` | A gate failed, the checkout had uncommitted changes, or the verifier broke or was removed by the run. |
| `timed-out` | `CRATIS_VERIFY_DEADLINE_SECONDS` passed first. |
| `unavailable` | The repository has no delivery verifier. |

The push comes first because a build that exceeds the container's memory or disk limit ends
the container, and with it anything not pushed. Wait for the callback before opening a pull
request, and open one only for a `verified` entry whose commit is still the branch's tip.
A branch that an earlier run pushed is verified again when this run adds nothing to it, so a
retry reports on it too. An absent field means nothing was verified: no commits on the branch, a run without a branch, or a host-prepared,
bundle-diff or restricted (`DIRECT_REPOSITORY_CHECKOUTS`) job.

Set `CRATIS_VERIFY_DEADLINE_SECONDS` to an integer from 1 through 14400 to bound each
repository; unset or empty defaults to 3600. An invalid value fails the run at startup with
`[verify-config]`. Leave room for it in `WorkerDeadline`. A failed session, and a container
that is stopped or evicted, pushes without verifying.

The gates' environment carries none of the worker's credentials. They are the repository's own code, which
the agent can change, so treat the result as evidence of a local build and not as a
security control: required CI and review still decide the merge.

## Running-worker protection

Every worker pod template carries
`cluster-autoscaler.kubernetes.io/safe-to-evict: "false"`, alongside its existing
managed-by and network-policy labels. This asks Cluster Autoscaler not to evict the
pod during scale-down, independently of a PodDisruptionBudget. It does not prevent
explicit deletion, node failure, or other eviction mechanisms. See the
[Cluster Autoscaler scale-down exclusions](https://github.com/kubernetes/autoscaler/blob/master/cluster-autoscaler/FAQ.md#what-types-of-pods-can-prevent-ca-from-removing-a-node).

The runtime retains its 120-second termination grace period, credential mount,
non-root execution, and resource declarations.

## Deadlines and mounted configuration

`WorkerRuntimeOptions.WorkerDeadline` sets the Kubernetes Job's
`ActiveDeadlineSeconds` (default: 48 hours). The last optional parameter of
`WorkerJob`, `TimeSpan? Deadline = null`, overrides that setting for one job.
A non-positive job value falls back to the option; a non-positive option falls
back to 48 hours. Positive fractional seconds round up. Docker has no equivalent
and ignores both settings.

Before contacting the cluster, `Start` counts the UTF-8 bytes of every mounted
file: rendered credentials, prompt, configuration files, and readiness marker.
The payload budget is 1,032,192 bytes: the Kubernetes Secret limit of 1 MiB minus
a 16 KiB safety margin for serialization and metadata. An oversized payload
returns `WorkerLaunchOutcome.ConfigurationTooLarge`, without creating or removing
anything. The error log names the total bytes, budget, and three largest files
with their byte counts, never their contents. Reduce the configuration before
retrying; the refusal is not a transient cluster failure.

## Bundle-in, diff-out workers

Use `DIRECT_RUN_MODE=bundle-diff` when you want generated changes back for your
own verifier rather than granting the worker repository access. Keep configuration
files to `prompt.md` and `request.json`; send the tree as a git bundle, not as
mounted source files. Unset or any other run-mode value keeps the existing behavior.

The mode accepts these ordinary environment variables:

| Variable | Contract |
| --- | --- |
| `DIRECT_BUNDLE_URL` | Required HTTP GET target for a self-contained git bundle. |
| `DIRECT_RESULT_URL` | Required HTTP POST target for the result JSON. |
| `DIRECT_REQUEST_FILE` | Required mounted `request.json` path. `.baseCommit` must be a full commit hash present in the bundle; other fields are for the agent, not interpreted by the worker. |
| `DIRECT_PROMPT_FILE` | Mounted `prompt.md` path, using the existing prompt-file contract. |
| `DIRECT_CALLBACK_URL` | Existing start/completion/failure callback. |
| `DIRECT_PROGRESS_URL` | Optional phase and Claude agent progress POST target. |
| `DIRECT_EVIDENCE_URL` | Optional POST target for the execution-evidence summary; Claude Code only in this release. |
| `DIRECT_CORRELATION` | Optional opaque JSON object, forwarded without interpreting its keys. Invalid JSON or a non-object logs a warning and becomes `{}`. |
| `DIRECT_CONTEXT_MCP_URL` | Optional read-only HTTP MCP endpoint, configured as Claude server `context` only when its token is also supplied. |
| `DIRECT_TOOLS_MCP_URL` | Optional Direct tools MCP endpoint, configured as Claude server `direct_tools` and authenticated with `DIRECT_CALLBACK_TOKEN` (see [Branches and Direct tools](#branches-and-direct-tools)). |
| `DIRECT_WORK_ID` | Phase `runId`. |
| `DIRECT_HARNESS`, `DIRECT_MODEL`, `DIRECT_PROVIDER` | Existing harness and model selection. Claude Code is the V1 target; Pi and Copilot also deliver results, without MCP. |
| `DIRECT_STRUCTURED_RESULT_FILE` | Worker-exported `/tmp/agent-result.json`, outside `/workspace`. Tell the agent in your prompt to write its optional structured result there. |

Deliver credentials through the existing `DIRECT_SECRETS_FILE` mount, not the
container specification. `DIRECT_CALLBACK_TOKEN` authenticates bundle GET, result
POST, callbacks, and phases with `Authorization: Bearer`. Optional
`DIRECT_CONTEXT_MCP_TOKEN` authenticates the Claude context server with the same
header shape. Provider credentials retain their existing names and handling.

The worker refuses even empty settings of `GITHUB_TOKEN`, `GH_TOKEN`,
`DIRECT_PUSH_TOKEN_URL`, `DIRECT_CLONE_CREDENTIALS`, `DIRECT_REPOSITORY_URL`,
`DIRECT_REPOSITORY_URLS`, `DIRECT_REPOSITORY_CHECKOUTS`, `DIRECT_BRANCH`, or
`DIRECT_FETCH_BRANCHES`. It verifies the bundle and checks out `baseCommit` on a local branch in
`/workspace`, without configuring a remote, cloning remotely, or pushing.
A local git identity is supplied when you do not provide one. This mode's
entrypoint contract is not a network sandbox: isolate the worker and expose
only the context and result capabilities it needs.

The optional agent result file contains `{outcome, gaps, summary, selfChecks}`.
It must be one JSON object; `outcome` and `summary`, when provided, are strings,
and `gaps` and `selfChecks` are arrays. Missing or invalid content falls back to
empty arrays and the harness's final result text. Only `outcome: "Refused"`
changes the worker-computed outcome. `touchedFiles` always comes from git,
never from the agent.

The result POST carries this shape:

```json
{
  "diff": "",
  "sha256": "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
  "structured": {
    "outcome": "NoChanges",
    "touchedFiles": [],
    "gaps": [],
    "summary": "No changes needed",
    "selfChecks": []
  },
  "usage": {
    "inputTokens": 0,
    "outputTokens": 0,
    "costUsd": 0,
    "durationMs": 0,
    "cpuSeconds": 0,
    "memoryBytes": 0,
    "model": "",
    "provider": "anthropic",
    "harness": "claude-code"
  },
  "correlation": {}
}
```

### Result contract

The [JSON Schema](https://github.com/Cratis/AI/blob/main/Source/AgentHarnesses/contracts/agent-worker-result.schema.json)
and [sample](https://github.com/Cratis/AI/blob/main/Source/AgentHarnesses/contracts/agent-worker-result.sample.json)
publish the Studio-compatible result contract. Run
`node Source/AgentHarnesses/contracts/check-result.mjs result.json` to check a
payload: exit 0 means valid, 1 prints the failing clause, and 2 means the check
could not run. The checker also bounds raw usage JSON and metadata without the
diff, conservatively accounting for Studio's Web-default Unicode/HTML escaping.
Studio owns the configured diff-byte limit, checksum and patch validation.

Before posting, jq drops null gap/self-check items, turns other non-strings into
compact JSON text, and caps each list at 1000 items. Summary and list items are capped at 8192 UTF-16 units (Studio's
character measure), with a trailing `…` inside the limit and no split surrogate
pair. If the metadata is still too large, the worker drops trailing gap/self-check
items and appends a final marker to each affected list naming its dropped count.
It can shorten the summary further to make room. Git's touched-file list is never
truncated: more than 10000 files or oversized harness-owned metadata fails delivery
with the clause instead of posting. Only the three advisory fields are rewritten;
usage and correlation retain their original JSON bytes. The checker is read-only,
rejects case-variant aliases of known result/structured properties, and distinguishes
contract failures (exit 1) from internal errors (exit 2).

Standalone checks require four correlation GUIDs. The harness passes
`--correlation launch.json`: if the launch supplied valid `job`, `session`,
`application` and `feature` GUIDs, the checker requires those same values.
Otherwise it checks only that correlation is an object, preserving the existing
opaque/missing-correlation behavior. Such results are **not Studio-ready**;
Studio callers must supply all four request IDs. Schema consumers should use the
strict schema and sample for Studio, not relax Studio's correlation validation.

The worker snapshots committed, uncommitted, and untracked non-ignored changes
through a temporary git directory and index, leaving the agent's index unchanged
even when it holds a stale lock. It captures one `git diff --binary` against the
baseline. Paths whose old or new content is not valid UTF-8 use git binary patches;
path names remain git-quoted. The worker validates the diff's UTF-8 and the JSON
round-trip checksum before posting, failing without delivery on a mismatch.
The SHA-256 covers
the exact diff bytes in the JSON string, including trailing newlines. Both the
diff and POST body travel through files, not command-line arguments.

Outcomes are `Completed` for a non-empty diff, `NoChanges` for an empty diff,
`Refused` only when declared by the agent, and `Cancelled` on termination.
These describe delivery, not acceptance. `selfChecks` are advisory claims;
only your verifier decides whether to accept the changes.

A successful result POST precedes the `diffReady` phase and the existing
`completed` callback with usage. Exhausted result-delivery retries produce
`failed` with `Could not deliver the result` and exit 1, never completion.
An agent failure uses the existing failure callback and sends no result.
Usage follows the harness's measurements; unavailable measurements are zero,
including usage not yet finalized when cancelled.

All three harnesses emit phases in order: `started`, `cloned` (bundle checked
out), `agentRunning`, `diffReady`. Each POST uses the existing progress shape
with `note` plus these fields:

```json
{
  "note": "cloned",
  "schemaVersion": 1,
  "kind": "phase",
  "phase": "cloned",
  "sequence": 2,
  "timestamp": "2026-10-09T12:00:00Z",
  "harness": "claude-code",
  "runId": "work-id",
  "correlation": {}
}
```

Sequence numbers start at 1 and timestamps are UTC ISO-8601. A phase POST
failure is logged and does not fail the run; its retries are short and bounded.
Result and phase requests run in the background with interruptible waits and
bounded request/retry times. Claude's existing `report_progress` MCP tool remains
available independently. Pi retains its reviewed extensions except the MCP adapter.

On SIGTERM the worker stops the agent process tree, captures the partial diff,
and attempts a `Cancelled` result POST with at most 35 seconds of HTTP retry
and request time, within the pod's 120-second grace period. It exits 143 and
never pushes or reports successful completion. An in-flight result or phase
request is stopped first. Once a result POST has succeeded, cancellation exits
without sending a second, Cancelled result. Cancellation before checkout has no
workspace diff to deliver. SIGINT follows the same path with exit 130.

### Execution evidence

Set `DIRECT_EVIDENCE_URL` to receive one `session` summary after Claude Code
exits, in bundle-diff or clone/push mode. The worker never sends the summary to
`DIRECT_PROGRESS_URL`. It uses `DIRECT_CALLBACK_TOKEN` as a bearer token when
one is supplied. The POST has a 3-second request timeout, one retry and a
5-second retry window. Recording or delivery failure is logged without changing
the run's exit status.

Evidence includes counts and metrics, not prompts, tool inputs or outputs, file
contents, environment values, or credentials. Tool names must match the name
pattern and be registered by Claude Code in that session's `system/init` event.
System and result subtypes are fixed enums. Model names must match
`^(claude|glm)-[a-z0-9][a-z0-9.-]{0,63}$` in full. Unknown values and overflow
from capped name collections are folded into `other`. `runId` and `correlation`
are caller-owned; do not put secrets in `DIRECT_WORK_ID` or `DIRECT_CORRELATION`.
If the envelope would exceed 16384 UTF-8 bytes, the worker omits `tools` and
sets `capabilities.tools` to `false`. It skips delivery if the remaining envelope
still exceeds the limit.

The [execution evidence schema](https://github.com/Cratis/AI/blob/main/Source/AgentHarnesses/contracts/execution-evidence.schema.json)
describes both envelope kinds. A session summary looks like this:

```json
{
  "schemaVersion": 1,
  "kind": "session",
  "sequence": 1,
  "timestamp": "2026-10-09T12:00:00Z",
  "harness": "claude-code",
  "runId": "work-id",
  "correlation": {},
  "eventId": "session",
  "capabilities": {
    "turns": true, "tools": true, "toolErrors": true, "subagents": true,
    "toolDurations": false, "tokens": true, "cacheTokens": true, "cost": true, "resources": true
  },
  "payload": {
    "outcome": "completed",
    "resultSubtype": "success",
    "isError": false,
    "durationMs": 4932,
    "apiDurationMs": 3720,
    "reportedTurns": 3,
    "usage": {
      "inputTokens": 72, "outputTokens": 288, "cacheCreationInputTokens": 1280,
      "cacheReadInputTokens": 2048, "costUsd": 0.019
    },
    "permissionDenials": 0,
    "turns": { "main": 2, "subagent": 1 },
    "subagents": 1,
    "tools": [
      { "tool": "Bash", "calls": 2, "errors": 1, "subagentCalls": 0 },
      { "tool": "Read", "calls": 1, "errors": 0, "subagentCalls": 1 }
    ],
    "systemEvents": { "init": 1 },
    "models": ["claude-sonnet-4-6"],
    "stream": { "lines": 8, "malformedLines": 0 },
    "exitCode": 0,
    "cpuSeconds": 1.25,
    "memoryBytes": 162529280
  }
}
```

## Failures caused by a spent quota

A worker whose agent session is turned away because the provider's quota,
spend limit or credit is used up still sends the `failed` callback, with up to
four extra fields so the dispatching product can continue the work on another
provider instead of retrying the same one:

```json
{
  "status": "failed",
  "detail": "API Error: 429 {\"type\":\"error\",\"error\":{\"type\":\"rate_limit_error\",\"details\":{\"error_code\":\"enforced_spend_limit_reached\"}}}",
  "inputTokens": 0,
  "outputTokens": 0,
  "costUsd": 0,
  "durationMs": 0,
  "cpuSeconds": 1.2,
  "memoryBytes": 3047424,
  "reason": "quotaExhausted",
  "provider": "anthropic",
  "model": "sonnet",
  "vendorCode": "enforced_spend_limit_reached"
}
```

| Field | Contract |
| --- | --- |
| `reason` | `quotaExhausted` when the session's own error says the quota is spent. It is the only value today. |
| `provider` | `DIRECT_PROVIDER` when set. Otherwise `anthropic` for Claude Code and `github-copilot` for Copilot. |
| `model` | `DIRECT_MODEL`, when set. |
| `vendorCode` | The vendor's error code (`enforced_spend_limit_reached`, `insufficient_quota`, `billing_hard_limit_reached`) when the error text carries one. |

The worker reads the signal from what each harness already reports: Claude
Code's errored `result` event, Pi's `stopReason: "error"` message, and
Copilot's final text on a non-zero exit. Besides the vendor codes it recognizes
Anthropic's "credit balance is too low", OpenAI's "exceeded your current
quota", and Claude Code's own subscription-limit messages such as "You've hit
your weekly limit". Short-term throttling is not reported this way.

Every other failure sends the `failed` callback exactly as before, with no
`reason` field. A Claude Code session that exits 0 but ends with an errored,
quota-exhausted result is reported `failed` rather than `completed`.
Scheduling the continuation belongs to the dispatching product. Outside
bundle-diff mode the worker has already pushed whatever the agent committed, so
the branch carries the work done so far.

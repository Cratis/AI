<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Unattended guards

An unattended lane has nobody to answer a question. The contract is checkable:
no hook or tool may wait for interactive input, and every command has a time
box.

## The no-prompt contract

- Every command runs without a terminal prompt: explicit flags, values passed
  by argument or environment, stdin closed (`< /dev/null`). Set
  `GH_PROMPT_DISABLED=1` for the GitHub CLI and `GIT_TERMINAL_PROMPT=0` so Git
  fails instead of asking for credentials.
- Every command has a deadline. A hung command is killed by its box, not
  waited on.
- A hook that would ask is a blocker, not an obstacle. Never loosen a hook,
  allowlist or guard to avoid a prompt; report it. Treat a denial as a stop, not
  permission to try another route.
- Never type secrets into a prompt or expose them in command output.

## Time boxes

The values and override bounds for the first three boxes are the defaults in
the placeholders reference in `cratis-orchestration-lanes`;
a brief may override within those bounds. The queue wait is set by the brief.

| Box | Value from | Action at the limit |
|---|---|---|
| Targeted check | Lanes defaults | Stop and diagnose |
| Build or test phase | Lanes defaults | Stop and diagnose; longer needs approval |
| Detach threshold | Lanes defaults | Run detached; do not wait |
| Queue wait | the brief | Send a `blocked` message |

## A silent command is diagnosed

A command that prints nothing is not "still working". Inspect: is the process
alive, what is it waiting on (a prompt, a lock, the network), what changed in
its output directory. Fix the cause or report it; do not extend the box.

## Detach rule

Work expected to exceed the detach threshold runs detached, with output going
to a file under `<work-root>`, and reports through a completion notification.
The lane does not poll it by hand. Where the harness has no notification, the
blocking watch described in `cratis-engineering-ci-gates` holds the wait.

## Checkable example

Set the repository and pull request number first. Run this read-only
inspection within the targeted-check time box:

```sh
GH_PROMPT_DISABLED=1 gh pr view "$pr" --repo "$repo" --json state,headRefOid < /dev/null
```

Expect exit 0 and the state and head SHA. Any failure or timeout blocks that
check. GitHub CLI prompt suppression does not authorize a merge or bypass a
hook; only the designated merge owner may act on the verified state.

If the brief uses GNU `timeout`, status 124 normally means its deadline expired. `timeout` is not installed on every platform; where it is missing, use the harness's command limit. A harness may report a timeout differently. In either case record a timeout, stop and diagnose; do not count it as a gate result.

<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Placeholders and defaults

Nothing here is configuration read by code. The templates use `<placeholders>`;
the coordinator fills them in a brief. The defaults are documented values a
brief may override, within the bounds shown.

## Placeholders

| Placeholder | Meaning |
|---|---|
| `<lane-id>` | Short alphanumeric id of one lane; unique per repository |
| `<operator>` | The human who owns the goal |
| `<coordinator>` | The sole register writer, responsible for accepting deliveries and coordinating any authorized merge |
| `<repo>` | The repository (`owner/name`) the work targets |
| `<task>` | Short slug of one coordinated task; names the folder under `<work-root>` that holds its briefs and handoffs |
| `<branch>` | The lane's own branch; no other lane commits to it |
| `<base-sha>` | Full SHA the lane's branch starts from; the brief is stale when it is not an ancestor of `HEAD` |
| `<worktree-path>` | The lane's worktree, outside the main checkout's tree |
| `<work-root>` | Absolute path of the one directory shared by all lanes for the claim register, briefs, inboxes, outboxes and handoffs; default the main checkout's `.ai-work` |

## Defaults

| Default | Value | Override bounds |
|---|---|---|
| Claim lease expiry | 4 hours from the coordinator's grant or renewal | 1 to 24 hours; expiry stops writes without transferring ownership |
| Blocked-report threshold | 20 minutes waiting | 5 to 60 minutes |
| Review round cap | 3 per work item, owned by `cratis-engineering-review-rounds` | Lower only; never raise |
| Targeted-check time box | 120 seconds | Up to the build or test phase time box; a silent command is diagnosed, not given more time |
| Build or test phase time box | 300 seconds | Above 600 seconds, explain why and proceed if the user requested the suite; otherwise ask |
| Detach threshold for long work | 600 seconds | At most 600 seconds; work beyond it runs detached and reports through a completion notification |
| Work root | The main checkout's `.ai-work` | Must be that folder or a folder inside it, given as an absolute path |

A brief states each override explicitly. An override never weakens a rule,
a required gate or the escalation list.

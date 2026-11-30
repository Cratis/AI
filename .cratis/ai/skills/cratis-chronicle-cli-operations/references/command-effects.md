<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Chronicle CLI effects

Use the installed version’s `cratis llm-context` catalog when it differs from this table. Effects are `read-only`, `local`, `mutating` and `destructive`; every other or unknown
effect is a state change. `requiresConfirmation=true` fails non-interactively
without `--yes`, independently of effect. Confirmation is not authorization.

All paths below start with `cratis chronicle`. These classifications are examples, not an allowlist.

| Path | Effect | requiresConfirmation |
| --- | --- | --- |
| `login` | local | false |
| `logout` | local | false |
| `workbench` | destructive | false (its actions have their own dialogs) |
| `applications add` | mutating | false |
| `applications remove` | destructive | true |
| `constraints reindex` | destructive | true |
| `jobs delete` | destructive | true |
| `jobs resume` | mutating | true |
| `jobs stop` | mutating | true |
| `observers clear-partition-quarantine` | mutating | true |
| `observers clear-quarantine` | mutating | true |
| `observers fast-forward` | destructive | true |
| `observers remove` | destructive | true |
| `observers replay` | destructive | true |
| `observers replay-partition` | destructive | true |
| `observers retry-failed-partitions` | mutating | true |
| `observers retry-partition` | mutating | true |
| `recommendations ignore` | mutating | true |
| `recommendations perform` | destructive | true |
| `streams closed reopen` | mutating | true |
| `subscriptions add` | mutating | false |
| `subscriptions remove` | destructive | true |
| `users add` | mutating | false |
| `users remove` | destructive | true |

See [recovery outcomes](recovery-and-comparison.md) for refusals and
acceptance versus completed work. `jobs delete` exits nonzero on declined/unavailable
confirmation; success means deletion requested, not completed removal.

The catalog marks `report-error` read-only, but the guard deliberately blocks that command because it opens an
external browser issue form. `chronicle version` is not a command in this
catalog; server version is included in diagnostic output.

- `observers remove` deletes observer records across all namespaces, leaves read-model data and refuses running or subscribed observers.
- `observers clear-partition-quarantine` resets the retry budget and retries unless `--no-retry` is set.
- `workbench` is a destructive-capable interactive surface and uses table output only.

The guard covers `chronicle` only. `direct login|logout|status|use` declares
`mutating` but is outside that guard's scope, as are other top-level groups.
Do not infer authorization from the absence of a guard.

## Preflight for a write

1. Identify the exact server, store, namespace, sequence and target. Use a read-only Chronicle command with the same target overrides and `--debug` to [verify the redacted effective target](project-tooling.md#reach-the-right-server). Capture pre-state and the failure that justifies the operation.
2. Show the intended change and dry run where supported. Prepare an inverse or compensation when possible. Obtain explicit authorization for the exact action and separate authorization for an irreversible action.
3. Re-read the target immediately before acting. Stop on drift. A command with a confirmation prompt needs `--yes` in a non-interactive session; that flag confirms the operation, not authorization. Additive `users add`, `applications add` and `subscriptions add` do not prompt. Do not infer execution from exit zero alone; some commands exit zero when an interactive prompt is declined.
4. If the installed guard blocks the operation, do not retry or bypass it. Report the exact command, target, intended change and why it is needed for an authorized operator to handle.

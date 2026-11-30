<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Interpret CLI inspection results

## Contents

- Choose the output format
- Where to look
- Read what comes back

## Choose the output format

There is one output flag, `-o` / `--output`, with values `table`, `plain`,
`json`, `json-compact`, and `auto`. **There is no `--json` flag.**

- `auto` (the default) resolves to `json-compact` when an AI-agent environment
  is detected, `plain` when `NO_COLOR` is set, `json` when stdout is redirected,
  and `table` otherwise.
- `-q` / `--quiet` prints identifiers only, one per line — what you want when
  piping one command into another. Combined with a JSON format it yields a JSON
  array of identifiers.
- Prefer `plain` for large listings; JSON repeats every field name on every row.
  Prefer `json`/`json-compact` for `show`/`get` commands where you need the
  nested structure.

Exit codes are stable and worth branching on: `0` success, `1` not found, `2`
connection error, `3` server error, `4` authentication error, `5` validation
error. Some commands use `8` (`inconclusive`) when the outcome is unknown.
JSON errors carry an `error` code such as `not_found`, `connection_error`,
`server_error`, `authentication_error` or `validation_error`.

## Where to look

| Question | Where to look |
| --- | --- |
| Is the server healthy at all? | `cratis chronicle diagnose`; `--all-namespaces`, `--all-event-stores`, `--watch --interval <seconds>`; non-zero for unhealthy, quarantined or incomplete checks |
| Why has this read model stopped updating? | `chronicle failed-partitions list --observer <id>` — inspect the partition failure records |
| An observer is quarantined — why? | `chronicle failed-partitions show <observer> <partition> --detailed`, with attempt history |
| Did this event actually get appended? | `chronicle events get --event-type <type> --event-source-id <id>` (pass `--from` and `--to` to bound the read; `events tail` only returns the highest position) |
| What is this event's shape in the store? | `chronicle event-types list`, then `chronicle event-types show <type>` |
| Is this projection registered? | `chronicle projections list`, then `chronicle projections show <id>` |
| What does the read model actually hold? | `chronicle read-models get <read-model> <key>`, or `read-models instances` |
| Is a replay or migration still running? | `chronicle jobs list`, then `chronicle jobs get <id>` |
| What does the server itself recommend? | `chronicle recommendations list` |

Classify inspection through `effect=read-only` in `cratis llm-context`, not a
remembered allowlist. `chronicle report-error` is cataloged read-only, but opens
a browser issue form; the harness guard deliberately blocks that external UI
action.

`read-models get|snapshots|instances <READ_MODEL>` takes the **Identifier** column
of `read-models list`, not the container name. `events get` accepts `--sequence`,
`--from`, `--to`, `--event-source-id` and `--event-type` (comma-separated, optional
`Type+gen`). It has no limit option: bound `--from`/`--to` and prefer `-o plain`.
The catalog recommends plain for `event-types list`, `projections list` and
`read-models instances`, and json-compact for `read-models get`.

## Read what comes back

- **A failed partition is not necessarily quarantined.** Eligible failures retry
  automatically under the configured budget; quarantined partitions stop retrying.
  Missing `IsQuarantined` is Unknown, not healthy. A stale value can mean lag or a
  stopped partition: inspect attempts and observer state rather than guessing.
  Clearing observer quarantine does not clear partition quarantine.
- **Fix the cause before replaying.** Replaying into an unfixed handler fails the
  same way and buries the original error under a newer one.
- **A quarantined observer does not resume by itself.** A quarantine ends when
  an operator clears it, or when the observer is subscribed again — for an
  application observer, when the client reconnects, for example after a
  redeploy. Clearing the quarantine is an explicit operation and the last step,
  not the first. A redeploy that restarts the client can also end the quarantine
  as a side effect, so check the observer's state before and after a redeploy.

Choose [command effects](command-effects.md) only for an explicitly authorized action. Clearing quarantine or retrying can repeat handler effects.

---
name: cratis-platform-diagnose-slice
description: Use when a delivered slice's outcome is missing or stale in a running Cratis application and the failing boundary is unknown. Not for a verified fresh query with a stale live view (use cratis-arc-diagnose-live-query), a confirmed failed observer (use cratis-chronicle-inspect-observer), or an unbuilt slice (use cratis-platform-deliver-slice).
---

# Diagnose a slice: find the first boundary that lost the update

## Contents

- How an update crosses a slice
- Default path
- Reactions and cross-store flow
- Capability catalog
- Report

## How an update crosses a slice

A slice's result crosses six boundaries. Follow the existing request to the first confirmed break; distinguish a missing effect from an unreadable or pending one. Stay read-only: writes, retries and replays can alter the evidence or duplicate committed work.

| Boundary | What proves it | Absent means |
| --- | --- | --- |
| Request → command | The actual request and command result or server trace | Confirmed rejection before append ends the trace; a failed or lost response alone does not establish that |
| Command → event | A correlated event in the store, namespace and sequence the writer used | Wrong destination or no matching append; confirm scope and successful read before concluding absence |
| Event → observer | The observer's last handled position is at or past the event, with no failed partition for its key | Lag, a paused partition, or an observer that is not registered or not connected |
| Observer → read model | The stored instance for the expected key | Mapping or key selection put the change elsewhere, or removed it |
| Read model → query | The query, run as the same caller and tenant, returns the exact ID | Scope, filter or authorization excludes a stored row |
| Query → live view | The rendered list shows the ID the fresh query returns | Delivery or rendering; hand off to `cratis-arc-diagnose-live-query` (where installed) |

- **Scope depends on the read.** Definitions and subscription listings are store-wide. Observer state and stored data are namespace-specific; event positions are also sequence-specific. Use the running application's tenant-to-namespace mapping, not the tenant name.
- **Positions.** A tail is the highest used position, not a count. On a successful read, `18446744073709551615` is the no-match sentinel. An observer that has handled nothing shows `(never)` in the CLI observer list; the JSON position is null or omitted.
- **Observers.** Every projection, reducer and reactor is an observer with a running state, a next position and a last handled position. A failed partition pauses that one key; the observer keeps handling other keys, so an advancing checkpoint does not clear a failed key. Projections run on the server. Reactors and reducers run their code in the application, so their observer shows `Disconnected` when no instance of the app is connected.
- **Read models.** A server-owned read model is stored by the server and readable by key. A client-owned one (`Owner: Client`, `Queryable: No`) is stored by the application; only the application can return it. A passive read model has no store; reading it by key replays that key's events, so it proves the mapping, not a stored row.
- **Correlation.** Match the command's `correlationId` to the event context. Also check source, type, position, time and `causedBy`; without a correlation match these are supporting evidence, not proof of which request wrote the event.
- **Observable snapshots.** An HTTP GET can be ready (`200`) or pending (`202`, `isReady: false`). Pending, timeout, authorization failure and query error are not empty data. Only interpret the exact ID after a successful, ready result.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

Python applications use Arc for Python and the Chronicle Python client (`cratis-arc-select-backend-sdk` where installed); this skill has no Python reference, so apply its steps to those APIs and name any gap.

## Default path

Use the `cratis` CLI for Chronicle reads and the application's own route for the query. Names in examples are illustrative.

1. **Fix the evidence first.** Record the original caller, tenant, request time, expected read-model key and command result with `correlationId`. Stop at a confirmed pre-append rejection, such as authorization or validation that prevented execution. A later command scope can fail after commit; if committed or uncertain (including a lost response), trace by correlation without resubmitting.
2. **Bind the scope.** Confirm where the CLI points before reading: `--server` wins, then `CHRONICLE_CONNECTION_STRING`, then the current CLI context (`cratis context show`), then `chronicle://localhost:35000`. Have the secret provider supply the connection string; never put credentials in shell history or output. If the endpoint, store or namespace the running app used is in doubt, run the app-side fixture check in `cratis-platform-configure-environment` (where installed) first; a successful CLI read proves the CLI's binding, not the app's.

   ```sh
   cratis chronicle diagnose --debug
   cratis chronicle event-stores list
   cratis chronicle namespaces list -e "$store"
   ```

   Rerun `diagnose` with `-e` and `-n` for the app's scope. A healthy sweep does not prove this update worked. In `-o json`, `checksComplete: false` and `checksCouldNotRun` identify incomplete checks; `connection.reachable: false` means no successful connection probe. Resolve access and scope before interpreting negative results.
3. **Resolve the route and sequence.** Use the actual request or generated proxy for the route, never a discovery catalog as the route table. Find the observer by type and read its `eventSequenceId` with `observers show`. If absent or on a different sequence, look for the append where the writer actually sends it, then check registration or routing. Never compare positions across sequences.

   ```sh
   cratis chronicle observers list -e "$store" -n "$ns" -t projection
   cratis chronicle observers show "$observer" -e "$store" -n "$ns"
   ```

4. **Was the event appended?** Set `$sequence` to the resolved sequence for this leg and look up the expected event source and type.

   ```sh
   cratis chronicle events tail -e "$store" -n "$ns" --sequence "$sequence" --event-source-id "$source_id" --event-type "$event_type"
   ```

   A matching position is not proof of this request. If authorized to read content, use `events get` with the same scope and filters, a narrow range and `-o json`, then match correlation. Otherwise ask an authorized operator to confirm the match and return the position only. **Do not use empty, zero, sentinel or not-found CLI output as proof of absence.** Some commands consume initialized payloads without checking Chronicle query success. Corroborate a negative with a result-checking read in the same scope, for example Chronicle MCP `get_events` or `get_tail_sequence_number`; if unavailable, report unknown.
5. **Did the observer handle it?** Compare the correlated position with the observer's last handled position in that exact scope. Use `cratis chronicle failed-partitions list --observer "$observer" -e "$store" -n "$ns"` and check the affected key even if the checkpoint has advanced. Write at 12, checkpoint at 11 means not yet caught up; if it remains behind within a bounded observation window, check state and failures. A confirmed failed partition, quarantine or stuck replay hands off to `cratis-chronicle-inspect-observer` (where installed).
6. **Is the row stored?** Use the listed `Identifier` and the mapping's key, not an assumed event source ID.

   ```sh
   cratis chronicle read-models list -e "$store"
   cratis chronicle read-models get "$read_model" "$row_key" -e "$store" -n "$ns" --sequence "$sequence"
   ```

   For client-owned state read from the owning app; passive results do not prove storage. Confirm a negative against the owning store or a successful scoped instance read. If the event was handled and the expected row is absent, check key selection and mapping with `cratis chronicle projections show "$projection" -e "$store"` for a projection.
7. **Does the query return it?** Repeat the original read with the same caller, tenant, arguments, filters, sorting and page. For an observable query see First result in your language reference. Use an overall deadline: bound a supported first-result wait or poll pending snapshots with a delay, never indefinitely. A first-result timeout means no ready result within the budget; a client/network timeout leaves the read unconfirmed. Only a ready, successful result can prove the query excludes the ID.
8. **Is it rendered?** Only when the fresh query includes the ID, hand off to `cratis-arc-diagnose-live-query` (where installed) to separate missed delivery from rendering.

Use `cratis <group> --help` or `cratis llm-context --topic <group>` (CLI 3.172.0+; plain `cratis llm-context` on older CLIs) to check the installed command surface. Inspect only authorized records; retain identifiers, not raw payloads.

## Reactions and cross-store flow

When the missing outcome is a reaction (a follow-up command, an outside call), the boundary after step 4 is the reactor's subscription, not a read model.

- Find the reactor with `observers list -t reactor` in the app's scope. If absent on a confirmed successful read, verify start-up discovery and registration. If disconnected or behind the trigger, check the live connection, state and failed key. `diagnose --require-observer` checks running state, not handling of this event.
- A passing reactor specification proves the reaction's logic, not the running subscription or completion of its external effect.

For a cross-store update, check the subscription leg in this order; see `cratis-platform-verify-service-handoff` (where installed) for the full check. Corroborate negative reads and compare positions only within one sequence.

1. Confirm the correlated event in the source namespace's `outbox`; apply step 4 with `--sequence outbox`. Appending only to `event-log` does not publish through the subscription.
2. The target lists a subscription for that source and event type: `cratis chronicle subscriptions list -e "$target_store"`.
3. The forwarding observer, id `<subscription id>-><target store>` and type `external`, lives in the source store and namespace on `outbox`; its last handled position and failed partitions say whether it forwarded. A new subscription forwards retained outbox history from the start, so it may still be catching up.
4. The event arrived in the target's `inbox-<source store>` sequence in the same namespace (`--sequence "inbox-$source_store"`).
5. The consumer observer in the target observes that inbox, not `event-log` (`observers show` prints its sequence); then continue from step 5 of the default path inside the target.

## Capability catalog

Chronicle reads take `--server`; store-scoped reads use `-e|--event-store`, and namespace-scoped reads also use `-n|--namespace` (context values first, otherwise `default` and `Default`). `event-stores list` is server-wide; `namespaces list`, `event-types`, `projections`, `read-models list` and `subscriptions list` are store-wide and ignore namespace. Other Chronicle reads below are namespace-scoped where applicable.

**Connection, output and outcomes**

- `--server <connection-string>`: target one server for one command; overrides `CHRONICLE_CONNECTION_STRING` and the context.
- `cratis context show`: inspect the current context's defaults.
- `cratis context list`: locate the right context if unsure which to use.
- `cratis chronicle auth status`: check the CLI's stored login for the server. If a login is needed, use `cratis chronicle login <user>` with a secure prompt, not a password argument.
- `-o|--output table|plain|json|json-compact`: the default picks `json-compact` inside an AI agent; use `plain` for long lists and `json` when you need nested fields.
- `-q|--quiet`: reduce list output to keys (a JSON array with an explicit JSON format); it can suppress messages or object output, so avoid for evidence capture.
- `--debug`: print the resolved context, redacted server, store and namespace (with their source) and call timing to stderr; proves which scope a read used.
- Exit codes: `0` success, `1` not found, `2` cannot connect, `3` server error or an unhealthy or incomplete `diagnose`, `4` authentication, `5` invalid options or an ambiguous identifier, `10` unexpected internal error.

**Health and scope**

- `chronicle diagnose`: one health report for the selected scope. Healthy means reachable, every check ran, no quarantined observer, no failed partition and every required observer running; disconnected or suspended observers and pending recommendations are reported but do not fail it.
- `diagnose --require-observer <id>`: repeatable; fail unless each observer is active or replaying. Ids match exactly and case-sensitively. Needs explicit `-e` and `-n` and cannot combine with the `--all-*` options.
- `diagnose --all-namespaces`: sweep all namespaces of the selected store when namespace is unknown.
- `diagnose --all-event-stores`: sweep all namespaces across stores when the store is unknown.
- `diagnose --watch -o table`: continuously refresh for a human monitoring a known issue; requires table output.
- `diagnose --interval <seconds>`: change the watch cadence; must be at least one second.
- `chronicle event-stores list`: discover valid `-e` values.
- `chronicle namespaces list`: discover valid `-n` values for that store.
- `chronicle recommendations list`: look for pending suggestions when a projection definition changed.
- `chronicle jobs list`: locate the job when an observer is replaying.
- `chronicle jobs get <job-id>`: inspect that job's progress, steps and errors.

**Events**

- `chronicle events tail`: highest matching position; the sentinel means no match only when the read is confirmed successful.
- `chronicle events get`: read events when authorized to access content; `plain` displays position, type, source and time; JSON adds generation, correlation, caused-by and payload. Plain output does not prevent retrieval of content.
- `--event-type <type>[,...]` on `tail`/`get`: narrow to event type IDs; a generation suffix does not restrict the generation.
- `--event-source-id <id>` on `tail`/`get`: narrow to the exact source involved in the request.
- `--from <n>` on `get`: start at this position (inclusive) to bound the history fetched.
- `--to <n>` on `get`: omit later positions from the output (inclusive, filtered after retrieval).
- `chronicle event-types list`: confirm registered type IDs and generations in a store.
- `chronicle event-types show <type[+generation]>`: inspect one registered generation and its schema.
- `chronicle streams closed list`: inspect closures after an append is refused for a closed stream.
- `--event-source-id <id>` on `streams closed list`: match the affected event source.
- `--event-source-type <type>`: narrow closure lookup by source type.
- `--event-stream-type <type>`: narrow closure lookup by stream type.
- `--event-stream-id <id>`: narrow closure lookup by stream identifier.
- `chronicle identities list`: look up the actor associated with `causedBy`.
- `--sequence <id>`: read another sequence, such as `inbox-<source store>`; default `event-log`.

**Observers**

- `chronicle observers list`: list states, positions, subscriptions and state-change times.
- `-t|--type reactor|reducer|projection|external|unknown|all`: narrow by type; `external` is the subscription's forwarding observer.
- `chronicle observers show <observer-id>`: inspect sequence, owner and event types. Uses the observer's sequence unless overridden with `--sequence`; matches an exact ID or unique fragment, ignoring case.
- Running states: `Active` (handling or waiting), `Replaying`, `Suspended`, `Disconnected` (no app connected), `Quarantined`, `Unknown`.
- `chronicle failed-partitions list [--observer <id>]`: paused keys with attempts and the last failed position.
- `chronicle failed-partitions show <observer-id> <partition>`: failure for one key, with all attempts and stack traces in JSON.
- `--detailed` on `failed-partitions show`: show every attempt and full traces in human-readable output.

**Read models and projections**

- `chronicle read-models list`: definitions with `Identifier`, `Container`, `DisplayName`, `ObserverType`, `Owner`, `Queryable` and `Source`.
- `chronicle read-models get <read-model> <key>`: keyed instance with its last handled position; pass `--sequence`. A CLI not-found is not enough to conclude the row is absent.
- `chronicle read-models instances <read-model>`: browse stored instances when the expected key is unknown.
- `--page <n>` on `instances`: zero-based page; enumerate all relevant pages before concluding absence.
- `--page-size <n>` on `instances`: bound the number of instances read per page.
- `chronicle read-models snapshots <read-model> <key>`: reconstruct state by correlation using `--sequence`; tabular/plain output shows event counts and a shortened instance, not event bodies. JSON can contain event payloads. This proves mapping, not storage; corroborate negative results with a read that checks success.
- `chronicle read-models occurrences <read-model>`: look at build/rebuild history.
- `--generation <n>` on `occurrences`: select the read-model generation whose history is relevant.
- `chronicle projections list`: find projection definitions in the selected store.
- `chronicle projections show <identifier> -e <store>`: inspect the declaration, mappings and model schema when a handled event left no row.
- `chronicle subscriptions list -e <target-store>`: check subscriptions into the target store and the event types they forward.

**Application (Arc)**

- `cratis arc commands list`: hints from `/.cratis/commands` when checking command discovery on a trusted development endpoint only.
- `cratis arc queries list`: hints from `/.cratis/queries` for query discovery under the same restriction. The CLI sends no credentials and accepts any server certificate: it works against a local development certificate, and a successful call does not prove the certificate is valid. Named groups or operations excluded from discovery can be callable; configured routes can differ. Catalog absence, including `401`, `403` or `404`, is not registration evidence.
- `--url <app-url>`: point Arc CLI at the specific dev host; otherwise it checks `ARC_URL`, launch settings, then the local default.
- Command result: read `isSuccess`, then `isAuthorized`/`authorizationFailureReason`, `isValid`/`validationResults`, `hasExceptions`/`exceptionMessages`, and `correlationId`. Correlate effects rather than inferring rollback.

**Conditional evidence sources**

Use the [alternate evidence catalog](references/evidence.md) when CLI results need corroboration (Chronicle MCP, including replay jobs), when the caller is using Arc MCP (discovery and read outcomes), or when you must compare the deployed slice against Studio intent, Direct gate evidence, Screenplay validation/diff or a Stage sandbox. None substitutes for a successful read of the actual running app in the original scope.

**Not for diagnosis**

Replays, retries, fast-forward, quarantine clearing, observer removal, job stop/resume/delete, performing or ignoring recommendations, constraint reindexing and reopening closed streams all change state. They belong to `cratis-chronicle-inspect-observer` (where installed) and `cratis-chronicle-cli-operations` (where installed), after the boundary is known. `cratis chronicle workbench` is an interactive dashboard for a human.

## Report

Name the first confirmed break, the evidence for each earlier boundary, and what remains unknown and why. Include the scope, correlation, relevant positions and exact expected key without disclosing secrets or payloads. Do not propose a reset, replay or retry as the fix for an undiagnosed loss.

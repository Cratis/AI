# What each refresh reads and how details open

Use this when a Workbench value looks stale, missing or inconsistent, or when
you need to know where a detail appears and what it leaves out.

## What a refresh reads

Every tick re-reads the whole scope as separate read-only requests that run in
parallel:

- **Server level:** server version and connection state, event stores,
  applications, users.
- **Event store level:** event type registrations, projection definitions and
  declarations, read model definitions, namespaces, subscriptions.
- **Namespace level:** observers, failed partitions, jobs, recommendations,
  identities and the event log's tail sequence number.

After the batch, Event Sequences skips the event-log read if the tail is
missing or zero. Otherwise it reads from the start of a 500-sequence lookback
(`tail − 499`, floored at zero), with no upper bound or exact row limit. Events
appended after the tail was sampled can appear in the result.

Periodic ticks do not read read-model instances. Opening a read model's overlay
starts another full fetch batch in the background, plus a first-page instance
request (up to 20 instances with total count). The overlay shows a loading
state, then the page, an empty result, or the instance error. It does not
refresh while open; reopen it for a fresh page.

The requests are independent. A failed list read normally returns empty while
other data can still be populated. Applications and Users distinguish denied
access with "Requires an administrator — run cratis chronicle login." Before
concluding that something does not exist, compare with the individual read
command for that object in the same scope. Values from different requests are
not one atomic snapshot.

## Where details appear

The sidebar lists the fifteen views only; there are no per-item entries.
Selecting a row fills the detail pane (toggle it with `Ctrl+\`, copy it with
`Ctrl+C`). Activating a row with `Enter` or a double-click opens:

| View | On activation |
| --- | --- |
| Most table views | An overlay of the same detail with buttons for the view's single-row actions; mutations still ask for confirmation. |
| Event Sequences | The event type's definition overlay (same as `D`). |
| Read Models | The definition plus the first page of instances and the total count. |
| Event Stores, Namespaces | Switches the session to that store or namespace. |

`V` in Event Sequences and Event Types lists observers subscribed to that type
ID, with their state and kind. Select one and press `Enter` or **Open
Observer** to jump to the Observers view filtered by its ID.

## What the detail leaves out

For each read below, append `--server "<server>" -e "<store>" -n "<namespace>"`
with the confirmed effective Workbench scope, not the context defaults. Add
`-o json` for machine-readable evidence. The event read applies `--to` after
fetching, so equal bounds restrict the output, not the server's scan.

| View | Detail shows | For the full record |
| --- | --- | --- |
| Failures | Attempt count and the five most recent attempts with each first message shortened | `cratis chronicle failed-partitions show <observer-id> <partition>`; for full attempts in table output, add `--detailed`. |
| Projections | The first 40 lines of the declaration | `cratis chronicle projections show <identifier>` |
| Read Models | Up to 20 instances from the first page and the total count when results are shown | `cratis chronicle read-models instances <read-model>` with `--page` and `--page-size`; one instance with `cratis chronicle read-models get <read-model> <key>` |
| Event Sequences | The recent event-log slice from the lookback | `cratis chronicle events get --from <seq> --to <seq>` for the selected row; `--sequence`, `--from`, `--to`, `--event-type` and `--event-source-id` for other reads |
| Event Types | The schema rendered for reading | `cratis chronicle event-types show <type>`; add `+<generation>` to the type for a non-default generation. |

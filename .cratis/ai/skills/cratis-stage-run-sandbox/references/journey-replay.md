# Author and replay a recorded journey

Use journey replay to compare a sequence of recorded command and query outcomes with a ready semantic sandbox. It calls the session's own modeled HTTP routes, not the isolated specification executor. Commands can change the live world even when expectations fail or the replay times out. Start a fresh disposable session for a clean comparison. Replay sends fresh loopback requests with no caller identity or cookies and does not follow redirects. In a persona sandbox Stage chooses callers as for other operations; replay does **not** act as an AuthProxy signed-in user. Test signed-in authorization through AuthProxy directly.

## File and request

POST the JSON file as `Content-Type: application/json` to `/stage/semantic/journeys/replay`. By default it runs all journeys in file order. Repeat `?journey=<name>` as query parameters to select several exact names; selection does not reorder the file.

```json
{
  "schema": "stage-journey/v1",
  "journeys": [{
    "name": "Delivery appears in the pending list",
    "steps": [
      { "command": "ScheduleDelivery", "input": { "id": "$new:delivery", "date": "${today+1d}" } },
      { "query": "PendingDeliveries", "expect": { "result": [{ "id": "${delivery}" }] } }
    ]
  }]
}
```

- `schema` must be `stage-journey/v1`; `journeys` is a non-empty array (up to 100). Each has a unique `name` and 1–100 `steps` (500 total). Body limit: 1 MiB. Unknown fields are invalid.
- A step has exactly one `command` or `query` with the modeled operation name (not an HTTP path). Check `GET /stage/routes`; use the qualified command name if ambiguous. Queries resolve by simple name. Use `input` on a command for its JSON body, `arguments` on a query for query-string parameters. Both are objects and can be omitted when empty. Query values must be strings, numbers or booleans; payload nesting is limited to 32 levels.
- A step may have a `name`. Names are 1–200 characters; optional `note` (up to 1,000 characters) and `evidence` (array of strings) on journeys and steps are echoed in the report, not evaluated. There is no `persona` step field.

## Expectations

- `expect.outcome` - `accepted` if omitted; use `rejected` for validation refusal, `unauthorized` for denied access, or `unsupported` for an engine refusal. A transport or unclassifiable answer is an error, not an expected outcome.
- `expect.messages` - for a non-accepted outcome, each expected string must occur case-insensitively in some actual message.
- `expect.response` - match the accepted command's response; `expect.result` - match the accepted query's data. Objects are subsets with case-insensitive property names; extra properties are ignored. An expected null matches null or missing. Strings compare ordinally, numbers by decimal value and booleans by value, without cross-type coercion.
- `expect.absent` - array of values that must not match any accepted query row; `expect.empty: true` - require missing or null data, or an empty array; do not combine `empty: true` with `result`.
- `expect.list` - array matching: `contains` finds distinct matching elements in any order; `ordered` requires the same relative order with extras allowed; `exact` requires the same length and a match at each position. Even in `exact`, objects inside arrays are subset matches.

## Bindings and UTC tokens

- `$new:<name>` as a whole string creates a fresh UUID on first use and reuses it within that journey. Use it for identities rather than reusing recorded identifiers.
- `bind` maps names to paths captured after the step matches: `$.response` for a command or `$.result` for a query, followed by `.property` and zero-based `[index]` segments, for example `$.result[0].id`. Missing or null capture is a step error.
- `${name}` substitutes a binding in input, arguments or expectations. As the entire value it preserves the bound JSON type; inside a string it interpolates text. An unknown binding is a step error. Each journey starts with fresh bindings, not fresh world state.
- `${now}` gives a UTC timestamp with milliseconds and `Z`; `${today}` gives a UTC date (`YYYY-MM-DD`); `${today+Nd}` and `${today-Nd}` offset it by whole days (1–5 digits for `N`).

## Retries and evidence

Commands are sent once. Queries retry mismatches about every 100 ms for up to 5 seconds unless `within` sets a different whole-millisecond window (clamped to 0–30,000; 0 reads once). A request error is not retried; each step has a 30-second ceiling. After a failed or errored step the remaining steps of that journey are skipped; other selected journeys still run if the replay has time.

A successful HTTP response returns `stage-journey-report/v1` with `isolation: "live"`. Check `passed`, the summary and each step's `status` (`passed`, `failed`, `error`, `skipped`); inspect `mismatches[].reason` for failures or errors and query `attempts` for retries. An expected rejection can pass a replay step; a green replay is evidence about the selected expectations, not about authorization under the signed-in caller or a rendered app.

HTTP failures: 400 invalid file or unknown selected journey, 413 oversized input, 415 non-JSON content type, 409 another replay running, 503 session or modeled routes unavailable, 504 whole-run timeout. A failure is not proof that no command ran.

---
name: cratis-stage-run-sandbox
description: Use when trying a Screenplay model without building an application - booting it in a disposable Stage sandbox with cratis run, exercising its commands, queries and screens, inspecting its facts and read models, replaying recorded journeys, or running its specifications in the Stage semantic engine; also when exporting a model as a published package and running Stage in published mode for real users. Not for generating application files (use cratis-stage-render-slice), proving a built application (use cratis-platform-deliver-slice or cratis-platform-diagnose-slice), or deciding whether a model is accepted (use cratis-screenplay-accept-model).
---

# Run a model in the Stage sandbox

## Contents

- What the sandbox is
- When to use it
- How a session behaves
- Default path
- Capability catalog

## What the sandbox is

`cratis run` starts Stage in Docker to execute a Screenplay model. Stage compiles the `.play` sources, checks what its engine can execute, exposes modeled commands, queries and screens, and appends facts to the container's in-memory Chronicle kernel. It neither builds nor proves an application and does not authorize rendering or deployment.

The sandbox uses CLI and HTTP, not an application SDK. For the validate, specs and run loop, first run `cratis screenplay guide` (CLI 3.171.0+).

## When to use it

| Need | Use (profile `cratis/stage`) |
| --- | --- |
| See the model behave: click its screens, send one command, read the result | `cratis run` (the default path below) |
| Execute the model's own specifications as a suite | A specification run in a session, or the standalone runner (see Specifications and journeys) |
| Compare the model with behaviour recorded from an existing system | Journey replay in a session |
| Decide whether a model is accepted | `cratis-screenplay-accept-model` |
| Generate application files | `cratis-stage-render-slice` |
| Run the model for real users without rendering | [Published mode and export](references/published-mode.md) |
| Prove a built application | `cratis-platform-deliver-slice` (profile `cratis/application`) or `cratis-platform-diagnose-slice` (profile `cratis/application`) |
| The model declares `authentication` or `onboarding` | Still `cratis run`; read `cratis-onboarding-runtime` first |

## How a session behaves

- **Startup.** Image pull, kernel boot, compilation and admission precede registration and world rebuild (`loading`, API 503). Wait for `ready` or `unsupported`, not just an open port.
- **Semantic engine (default).** Checks authorization, validation, requirements, conditional production and constraints before appending a batch of facts. Model refusal stops the CLI run. See [semantic runtime details](references/semantic-runtime.md) for code bodies, protected reads, date checks and sensitive facts.
- **Answers.** Commands return Arc's `CommandResult`: failed validation or constraints give 400 (constraint name in `reasonDetail`), denied callers 403, and unsupported operations 501 (`Stage-Unsupported-Capability` and `Stage-Unsupported-Artifact` headers). A model rejection is not an engine gap; neither is a successful interaction.
- **State.** Semantic read models live in Stage, not in Chronicle projections. Workbench shows the event log, not these views. In-memory facts accumulate uncapped until the container stops; keep sessions short. An unresolved append faults the session (`Unsupported(World)`, status `unsupported`) until restart.
- **Standalone identity.** On `/api/**`, Stage tries the user menu's `role` persona if authorized, then the first authorized persona. Without a requirement or qualifying persona, it uses the default: the menu's role, else the persona satisfying most module requirements, else the first declared; anonymous without personas. Authorization still applies. `/.cratis/me` sees the default and `/stage/**` gets no persona. Stage strips incoming identity headers; anyone reaching the port can act as the sandbox personas.
- **AuthProxy identity.** For `authentication`, the CLI sets `Stage:Sandbox:ForwardedIdentity=true`: Stage plays no persona and trusts the unsigned headers AuthProxy forwards for the signed-in user. Only enable this when **every request goes through AuthProxy**, which strips client identity headers and writes its own. Keep the Stage API private; use the proxied address for signed-in authorization tests, not replay.
- **Exposure.** Standalone ports bind to loopback. The model mount is read-only; it protects source files, not any external service the model calls.

## Default path

Have the model folder, a running Docker engine with `docker` on the path, and permission to start a local
container and exercise the chosen interaction; model acceptance grants none of these. Agree on the expected
result first. Names here are illustrative: scheduling a delivery should make it appear in the pending list.

1. **Prepare.** Use a folder holding only the intended application. Check its identities, services and
   extensions; if an effect could reach a shared system, stop until a disposable target is configured. Use
   synthetic data.
2. **Start.** Run `cratis run ./model` in the foreground. Wait for `Ready` and check the reported model, engine
   and warnings. On a refusal (exit `5`), record the grouped issues and diagnostics; do not switch engines or
   remove a requirement to make it start. When a script or an agent must keep working while the sandbox runs,
   use `cratis run ./model --detach -o json` and read `stageApi`, `workbench` and `container` from the output.
3. **Find the operation.** Use the printed API reference or discover routes via `GET /stage/routes`, `GET /.cratis/commands` and `GET /.cratis/queries`.
4. **Exercise once.** Send the agreed command (or use the screen, if the run reports an application address),
   check the result envelope, then query and check the exact item you created, not a row count. If it is
   missing, open the Workbench to tell a missing fact from a missing view update, and read
   `GET /stage/read-models/{id}` for the world's state. Do not repeat the command to diagnose the first attempt.
5. **Record and stop.** Record the model, engine, input and observed outcome. Stop with Ctrl+C or `cratis stop <container>` and confirm removal. Report what worked **in the sandbox**.

## Capability catalog

### `cratis run [PATH]`

- `PATH` - a folder (searched recursively, `.play` in any casing) or one `.play` file; default the current
  folder. A file mounts only itself, so use a folder for attachments and extensions. A path with a colon
  (other than a Windows drive letter) is refused before Docker starts.
- `--engine semantic|eventmodel` - choose the engine. Use `eventmodel` only for explicit compatibility work; it refuses some modeled rules and cannot prove authorization or constraints. Never switch to bypass a refusal.
- `--tag <TAG>` - select a specific `cratis/stage` image when the default is not appropriate.
- `--port <PORT>`, `--workbench-port <PORT>` - host ports for the Stage API (default 9090) and Chronicle
  Workbench (default 35000) when those are taken or several sandboxes run side by side.
- `--allow-remote` - standalone only: publish the unauthenticated API and Workbench on all IPv4 host interfaces. Use only on a trusted network with approval; does not change AuthProxy stack bindings.
- `--detach` - wait for readiness, print the addresses and container name, exit and leave the sandbox running.
  Refused (exit `5`) for models with `authentication`, `onboarding` or extensions, and with `--sample-data`.
- `--verify` - one-call check: compile, check Cratis target admission, start a disposable Stage, run the specs,
  optionally call one command (`--verify-command <NAME>`, `--verify-args <JSON>`) and one query
  (`--verify-query <NAME>`, `--verify-params <JSON>`), stop the sandbox and write one report; use `-o json`.
  Not with `--detach` or `--engine eventmodel`; `--timeout` bounds it (default 300 seconds).
- `--timeout <SECONDS>` - bound the wait for readiness; on expiry the container stops and the command exits `3`.
  `--detach` waits 300 seconds unless set (image pull not counted); a foreground run waits indefinitely.
- `--verbose` - stream the container's output instead of progress, and list every refusal after its grouped
  summary.
- `--sample-data [PACK]` - seed the model's user-authored sample data into the sandbox (semantic engine only).
  Without `PACK`, the first UI profile's bindings and then its active pack decide; a pack name or id overrides
  both. Only scalar projection properties are seeded; collection properties stay empty. Never reaches rendered
  applications.
- `--stage-setting <KEY=VALUE>` - set one Stage configuration key, relative to `Stage` with colon-separated
  sections (repeat for more); see Stage settings. Visible in process arguments, so never for secrets.
- `--package-set <FILE>`, `--packages <FOLDER>` - hand an approved package set to Stage when the UI profile
  uses packages beyond the shipped `core`, `scene.web`, `Cratis.Components`, `PrimeReact` and
  `Cratis.Blueprint.Default`; `--packages` holds one browser-build folder per package (default: the set's
  folder). An unapproved package is refused (`CLI-RENDER-007`) before Docker starts.
- `-e|--environment <NAME>` - settings and secrets for `authentication`, `onboarding` or extensions. Precedence: option, `CRATIS_ENVIRONMENT`, selected environment, then `development`. See `cratis-environments-and-secrets` (profile `cratis/cli`).
- `--auth-port <PORT>` (default 8080), `--lobby-port <PORT>` (default 8081), `--authproxy-tag <TAG>`,
  `--ante-tag <TAG>` - the AuthProxy and onboarding lobby stack started for `authentication` and `onboarding`
  models; the AuthProxy address is then the one to open. See `cratis-onboarding-runtime` (profile `cratis/stage`).
- Extensions - every `extension` must be pinned in `screenplay.lock` and its publisher allowed in
  `.cratis/extensions.json`; missing settings or secrets exit `5` naming keys, never values. List them first
  with `cratis config --requires <model>`. See `cratis-screenplay-author-extension` (profile `cratis/screenplay`).
- Model assets - files in `assets/` beside the model sources are served at `/assets/<path>`.

### Output and exit codes

- `-o table|plain|json|json-compact` - unset, an AI-agent environment gets `json-compact`, `NO_COLOR` gets
  `plain`, else `table`. Table shows progress and a ready summary; plain prints tab-separated key/value lines;
  `-q|--quiet` prints nothing (rely on the exit code); JSON prints nothing until ready, then one document with `status`, `engine`, `notes`,
  `warnings`, `path`, `eventModel`, `eventStore`, `stageApi`, `apiReference`, `workbench`, and when relevant
  `application`, `services`, `mailFolder` and (detached) `container`.
- Refusals are grouped as **Fix your model**, **Not supported by this engine yet** and **Ignored by this
  engine**; all block admission. JSON refusals are one stderr document with `error`, `message`, `suggestion`,
  `engine`, the complete `issues`, `notes` and `groups`.
- Exit `0` - stopped with Ctrl+C after Docker removed the container (a second Ctrl+C abandons the wait), or
  detached and ready.
- Exit `1` - the `--package-set` file is missing, or an extension cannot be resolved.
- Exit `2` - Docker is not installed or not on the path, or an extension's source is unreachable.
- Exit `4` - an extension registry refused the credentials, or the secrets passphrase is wrong.
- Exit `3` - not ready within `--timeout`, or a container stopped by itself (its last lines are shown).
- Exit `5` - model refused, invalid path or options, application-shell compiler errors, an unsatisfiable root
  template, missing environment keys, any other extension admission failure, or a disallowed `--detach`.
  Nothing is left running.

### `cratis stop [NAME]`

- `NAME` - the `cratis-stage-…` container a detached run reported; optional when exactly one sandbox runs.
- `--all` - stop every running Stage sandbox.
- Several sandboxes without a name list them and exit `5`; none (or no such name) running exits `1`; Docker
  unavailable exits `2`; a container still running after 30 seconds exits `3`.

### Stage settings

Pass with `--stage-setting` (or as `Stage__…` environment variables on a directly started container).

- `Sandbox:Users=true` with `Sandbox:UsersAllowRemote=true` - let the browser pick a modeled `user` to act as
  (both are needed in Docker). Development only; the host refuses to start on an `authentication` model.
- `Sandbox:Identity=false` - disable server-selected personas; this does not itself enable forwarded identity.
- `Sandbox:ForwardedIdentity=true` - trust unsigned identity from AuthProxy only on a proxy-only backend; incompatible with modeled users.
- `Specifications:TimeoutSeconds` - deadline for a specification run in the session (default 120, 1-600).
- `Journeys:TimeoutSeconds` - deadline for a journey replay (default 120, 1-600).
- `BodyWorker:Enabled=false` - refuse code bodies (`STAGE-IMPL-003`).
- `BodyWorker:WorkerPath` - select a provisioned worker, relative to the host binary if not absolute.
- `BodyWorker:CacheDirectory` - choose a private cache for compiled units.
- `BodyWorker:CallTimeoutMilliseconds` (50–30000) - limit an evaluation.
- `BodyWorker:MemoryLimitMegabytes` (32–4096) - limit worker memory.
- `BodyWorker:CompileTimeoutSeconds` (5–600) - limit compilation.
- `BodyWorker:ProfileVersion` (`3` or `4`) - target a scaffold profile.
- `Invocations:AllowVolatileOnce=true` - let `once` abilities run; the in-memory invocation ledger otherwise
  refuses them. `Invocations:Systems:<System>:MaxConcurrent|RequestsPerSecond|MaxAttempts` limit one system.
- `Development=false` - turn off the sandbox's development surfaces (anonymous user and tenant discovery,
  modeled users).

### Session HTTP surface

All on the Stage API address. None of it is a production security boundary; keep the session private.

- `GET /scalar/v1` - API reference with a request builder; `GET /openapi/v1.json` describes only the model's
  own operations.
- `GET /.cratis/commands`, `GET /.cratis/queries` - every command with its payload schema and route; every
  query with its read model and argument schema.
- `GET /stage/routes` - maps operation names to routes; ambiguous aliases are omitted and listed under `diagnostics`.
- `GET /stage/status[?wait=<seconds>]` - `state` (`loading`, `ready`, `unsupported`), `engine`, refusing
  `issues` and non-blocking compiler `notes`. `wait` (whole seconds, at most 300) holds the request while
  `loading`.
- `GET /stage/semantic/admission` - admitted and refused artifacts, state machines, workflows and
  specifications, with the missing capability and, for code bodies, a `location`.
- `POST /api/<module>/<feature>[/<sub-feature>]/<slice>/<command>` - run a command; append `/validate` for a dry
  run that enforces validation and authorization without committing facts.
- `GET /api/…/<slice>/<query>` - run a modeled query by its kebab-cased name; pass key parts and filters as query parameters.
- Conventional `all-<read-models>` and `get-<read-model>-by-id?id=<id>` - semantic one-shot reads from the world snapshot. Stage adds them only if the read model has at least one modeled query and none declare authorization. A modeled name wins on collision; composite keys get no conventional by-id route.
- EventModel queries - one-shot compatibility reads and filters over at most the first 500 Chronicle instances; not the semantic engine's limit.
- Live (observable) queries - add `?waitForFirstResult=true` to wait for the first result instead of 202,
  `Accept: text/event-stream` to subscribe; transports at `/.cratis/queries/ws` and `/.cratis/queries/sse`.
- `X-Correlation-Id`, `X-Tenant-Id` request headers - correlate a call with what it caused; pick the tenant.
- `GET /.cratis/me` - the caller as the session sees it (401 when anonymous); `GET /.cratis/users`,
  `/.cratis/tenants` - development discovery.
- `GET|PUT /stage/sandbox/acting-user` - list modeled users and select one (`{ "name": "<user>" }`, `null`
  clears) when modeled users are on; same-origin JSON only.
- `GET /read-models` (page), `GET /stage/read-models`, `GET /stage/read-models/{id}` - semantic read models,
  their properties, instance counts and current instances; 503 while loading, 404 under `eventmodel`.
- Chronicle Workbench - `https://localhost:<workbench-port>` (HTTPS only, self-signed certificate, user `admin`,
  password `ChangeMeNow!`) or `/workbench` on the API address: events, event types, observers.
- `GET /stage/lifecycles` - state-machine instances and states, workflow runs and where they wait.
  `POST /stage/lifecycles/workflows/<workflow>/subjects/<id>/approvals/<approval>` with `{ "approved": true }`
  (optional `actor`) decides a waiting approval (202, or 404 when none waits); the approver's persona is not checked.
- `GET /stage/invocations[?status=<status>]` - ability invocations (`recorded`, `running`, `retrying`,
  `suspended`, `settled`, `failed`, `stopped`). `POST /stage/invocations/<identity>/reconciliation` with
  `{ "outcome": "returned"|<declared outcome>|"failed" }` (optional `output` JSON text, `actor`) records what the
  system did for a `stopped` `once` invocation and resumes its run. `POST /stage/invocations/<identity>/answer`
  with `{ "outlet": …, "payload": "<json>" }` answers a `suspended` one; the caller must satisfy its answer
  policy (403). Both: 202, 404 unknown, 400 bad outcome/outlet, 409 not waiting.
- `GET /stage/extensions` (JSON) or `/stage/extensions/view` (HTML) - inspect loaded and refused extension packages.
- `GET /stage/extensions/activation` (JSON) or `/stage/extensions/activation/view` (HTML) - diagnose backend activation after reaching a screen.
- `GET /stage/extensions/deliveries[?status=<status>]` - when inbound delivery is enabled, list metadata without bodies or header values. Filter by `pending`, `retrying`, `delivered`, `rejected` or `failed`.
- `POST /stage/extensions/deliveries/retry` with `{ "id": "…" }` - requeue a failed or rejected delivery (202; 404 unknown, 409 not retryable). Review the effect before retrying.
- `GET /stage/scene`, `/stage/locales`, `/stage/strings/{locale}`, `/stage/packages` - what the screens are
  drawn from; read them to inspect presentation, not behaviour.

### Specifications and journeys

- `POST /stage/semantic/specifications/run` with `{ "scopes": [] }` - run every specification; put semantic
  identities of the application, modules, features, slices or specifications in `scopes` to select. Each runs
  on fresh isolated state, never the live world. Returns a `stage-spec-run/1` report: HTTP 200 means a report,
  not a pass, so read every `results[].outcome` (`Passed`, `Failed`, `Unsupported`, `Cancelled`). An unknown
  scope yields an `Unsupported` record; a malformed one is 400; a refused model is 501; a timeout is 504.
  Changed sources need a restart before they can be tested.
- Standalone specification runner - a separate container job for a model without a session, for example in
  CI; see [semantic spec runner](references/semantic-spec-runner.md).
- `POST /stage/semantic/journeys/replay[?journey=<name>]` - replay recorded operations in the **live** semantic sandbox; commands can append facts. Replay makes new loopback requests without the caller's sign-in, not a test as the signed-in user. See [journey authoring and reports](references/journey-replay.md).

### Other ways to host a sandbox

- Direct Docker - `docker run --rm -p 127.0.0.1:9090:9090 -p 127.0.0.1:35000:35000 -v "$PWD":/eventmodel:ro
  cratis/stage:latest` if the CLI is unavailable. Set `Stage__Runtime__Engine=eventmodel` only for compatibility.
- Docker `--warm` (or `STAGE_WARM=true`) - start without a model for a one-shot handoff instead of mounting one. Use a disposable kernel: the handoff resets it.
- Warm `GET /stage/status` - reports `warm` before handoff and `loading` with `handoffId` after acceptance; after restart wait for that ID and `ready` or `unsupported`.
- Warm `POST /stage/load` with `{ "handoffId": "<uuid>", "files": [{ "path": "<relative path>", "content": "<text>" }] }` - replace the model directory, reset the kernel and restart Stage once on the handed model (202; 400 for a path outside the directory, 409 if already claimed). Chronicle stays running; this is not hot reload.
- External Chronicle kernel - mount a connection-string file and set `CRATIS_CHRONICLE_CONNECTION_STRING_FILE`
  (and a fixed `STAGE_EVENT_STORE`) to keep the event log across containers; the container then starts no
  kernel. Only when history must outlive the session.
- Reviewer feedback - host configuration `Stage:Sandbox:Notes:Enabled=true` plus the Notes backend's `Notes`
  options (at least `Notes:ApplicationName` and `Notes:PublicationId`) adds the feedback button and
  `/stage/model-references`; off by default, and the host refuses to start with incomplete options.

# The `cratis` CLI by step

## Contents

- How to read this map
- Set up the repository
- Model
- Try the model
- Produce code
- Build with a builder
- Write a generator or a kit for a builder
- Work with Studio and Direct
- Configure environments
- Inspect what runs
- Repair a running store
- Options on every command
- Commands kept in other skills

## How to read this map

One line per command, grouped by the step that uses it. This is a map, not the manual: run any command
with `--help` for its options, and follow the named skill for the procedure. `cratis llm-context` prints
the CLI's own description of itself for an agent: start with `--index`, read one part with `--topic <group|command>`, and use `--full` only for the whole catalog (CLI 3.172.0+; plain `cratis llm-context` is the full catalog on older CLIs and in scripts). Paths and names in the examples are illustrative.

## Set up the repository

| Command | What it does |
| --- | --- |
| `cratis new [template] --language csharp\|kotlin\|java -n <Name> -o <dir>` | Creates an application from a template. `cratis new list` shows the templates; `cratis update` refreshes them. Skill: `cratis-platform-start-application` |
| `cratis ai install` | Chooses profiles, languages and harnesses, installs this corpus into the repository and records the choice in `.cratis/ai.json` |
| `cratis ai update` | Re-synchronizes the recorded choice |
| `cratis ai status` | Shows what is configured, installed, available and locally modified; changes nothing |
| `cratis ai profiles list [--all]` | Lists the profiles the corpus offers; changes nothing |
| `cratis ai uninstall` | Removes Cratis-managed content, preserving files you own |

## Model

Authoring, checking and acceptance are separate. Nothing in this table accepts a model; acceptance is a
person's decision on one reviewed revision (`cratis-screenplay-accept-model`).

| Command | What it does |
| --- | --- |
| `cratis screenplay mcp [path]` | Runs the Screenplay MCP server. An AI client starts it; you rarely run it by hand. Without a path it serves `mcpServers.screenplay.root` from `.cratis/ai.json`, else the folder that already holds the `.play` files, else `Source`/`src` when it holds Screenplay workspace state, else a `Screenplay` folder that is created only on the first write. A configured root that does not exist, or `enabled: false`, refuses to start |
| `cratis screenplay mcp --project-root <dir>` | Resolves the model root from that project's `.cratis/ai.json` instead of the working directory |
| `cratis screenplay mcp --project-root-env <VARIABLE>` | Reads the project directory from an environment variable the AI host sets; refuses when the host does not supply an absolute path |
| `cratis screenplay desktop install`, `status`, `update`, `uninstall` | Installs, inspects, updates or removes the Screenplay server in Claude Desktop and ChatGPT Desktop |
| `cratis screenplay validate [path]` | Compiles the `.play` files and reports diagnostics; nothing needs to be running. In an iteration loop add `-o plain --min-severity warning`: it hides information diagnostics without changing exit codes. Run once without it for final evidence. Older `cratis` without `--min-severity`: drop that flag |
| `cratis screenplay diff <before> <after>` | Compares two model folders or `.play` files and reports the differences; `--format json` for a machine report |
| `cratis screenplay export [path] [--scope <address>] [-o <file>]` | Emits the executable semantic model as JSON |
| `cratis screenplay rename <address> <new-name> [folder]` | Renames a declaration without changing its identity; `--kind` disambiguates the address |
| `cratis screenplay baseline check [root]` | Read-only CI gate: compares the current model with the admitted release baseline |
| `cratis screenplay baseline admit [root] --release <label>` | Run in the release job only: records the event revisions that shipped in that release. Never use it to approve a draft; it does not authorize changing an already admitted revision. `--from-esm <file>` admits a shipped executable model instead of the current one |
| `cratis extension restore [--locked]` | Restores the extension packages a model depends on; `--locked` fails on a reference the lock does not pin |
| `cratis screenplay generate [path]` | Recovers a Screenplay from the source of an existing .NET application (Arc, or `--provider marten`/`critter-stack`) |
| `cratis screenplay conform <model-root>` | Compares a .NET application's structure with the model. A pass is structural: it does not prove behaviour or that Stage can render it |
| `cratis screenplay conform-namespace <model-root> --event-store <name> --namespace <name>` | Compares the model with what a Chronicle namespace has observed |
| `cratis view [path]` | Opens a .NET project as a read-only event model in the browser, from the documents its build embeds; when it embeds none, is not built, or with `--from-source`, they are generated from source in memory and never written |
| `cratis prologue start` | Sets up the capture of a running system that is not built on Cratis |
| `cratis llm use anthropic\|openai\|local`, `cratis llm show`, `cratis llm clear` | Sets, shows (key masked) or removes the model provider Cratis tools such as Prologue use. `use` takes `--api-key`, `--model` and, required for `local`, `--endpoint`; it prompts for what is missing, so pass them all when unattended. The key is stored in plain text in the user profile |
| `cratis prologue interpret <captures> --no-llm` | Interprets a capture into a `.play` locally. Without `--no-llm`, a configured model provider may receive the captured evidence; use that only with the owner's agreement |

## Try the model

| Command | What it does |
| --- | --- |
| `cratis run [path]` | Boots a disposable sandbox from a `.play` file or folder, with an in-memory event store. Needs Docker; `--detach` leaves it running, `--sample-data` loads sample data. Skill: `cratis-stage-run-sandbox` |
| `cratis stop [name] [--all]` | Stops a sandbox left running with `cratis run --detach` |

## Produce code

Rendering writes files. Plan with `--check` first and publish only when the person asked for code.

| Command | What it does |
| --- | --- |
| `cratis render [path] --name <App> --destination <dir>` | Renders the model into an application. Skill: `cratis-stage-render-slice` |
| `cratis render ... --check` | Plans without writing (loop with `-o plain --min-severity warning`, as for `validate`): exit 0 when current, 6 when changes are pending, 5 when planning or publication is refused |
| `cratis render ... --strict` | Requires strict acceptance after a safe publication; a publication that is not strictly accepted exits 9 |
| `cratis render ... --scope <Module[.Feature[.Slice]]>` | Renders only the named scope; repeat for several. Other scopes' files are preserved |
| `cratis render ... --target cratis\|axon` | Selects the renderer; `cratis` is the default |
| `cratis render ... --force` | Replaces managed files you edited; never overwrites unmanaged files |
| `cratis render ... --workspace <file> [--baseline <file>]` | Renders from a canonical workspace file instead of a model folder |
| `cratis render ... --upgrade-profile` | Moves an already rendered application to the newest scaffold profile |
| `cratis render ... --repository-root` | Includes repository-root CI files in the scaffold; only for a fresh repository the scaffold owns |
| `cratis render ... --project-name`, `--root-namespace`, `--file-header` | Sets the generated project and solution name, the root namespace and a header line for every generated file |
| `cratis render ... --package-set <file>` | Names the approved custom runtime packages the rendered frontend may use |

## Build with a builder

A builder turns slices into code with a coding agent, a deterministic generator or the packaged Cratis
builder. The AI levels (`code-ai`, `ai`) need an agent: `--agent`, or the one `cratis build init`
recorded for the project. Without `--level`, name an agent or a generator (`--exec <command>`).

| Command | What it does |
| --- | --- |
| `cratis build connect --studio [url] --organization <name>` | Registers this machine as a builder for an organization, once. Shows a code a maintainer enters in Studio |
| `cratis build init --kit <kit> [--agent <agent>]` | Installs a build kit into the project: `<kit>` is a kit Studio registers, a Git URL or a folder. `--agent` records the default agent; `--existing` prepares an existing codebase instead of scaffolding |
| `cratis build kit validate [path]` | For kit authors: validates a kit's manifest, files and skills; changes nothing |
| `cratis build run --level screenplay\|code\|code-ai\|ai` | Runs the build loop for the slices Studio hands this builder, at the chosen implementation level |
| `cratis build run --agent <agent>` or `--exec <command>` | Builds with your own coding agent (`claude`, `codex`, `gemini`, `copilot`, `opencode`, `cursor`, or `acp` with `--agent-command`) or with a deterministic generator. `--no-push` commits without pushing |
| `cratis build once --order <file>` | Builds one exported order offline, without Studio. Same agent, generator and level rules as `run` |
| `cratis build status` | Shows the builder connection, its sign-in and the project's kit and agent |
| `cratis build service install`, `status`, `uninstall` | Runs the build loop of a project as an always-on user service; `install` takes `--agent`, `--agent-command`, `--exec`, `--kit`, `--project`, `--verify`, `--no-guidance` and `--no-push`. It drops `--level`, `--target` and `--ai` without a message, so when you need them run `cratis build run` instead. It does not accept `--once`, `--board`, `--modeling`, `--name`, `--unattended`, `--docker` or `--image` |

Options that matter on `run` and `once`: `--verify <command>` (repeatable) runs in the project after
every build, and a failing one turns the outcome into `failed`; `--once` stops `run` after one slice;
`--ai studio` sends the agent's model calls through the organization's providers in Studio instead of
the agent's own sign-in (`local`, the default); `once` writes the outcome to standard output or
`--outcome <file>` and pushes only with `--push`. The project must be a Git repository without
uncommitted changes. A builder with no CLI configuration, such as a container or build server, takes
its connection from `CRATIS_STUDIO_URL`, `CRATIS_STUDIO_ORGANIZATION`, `CRATIS_BUILDER_ID` and
`CRATIS_BUILDER_TOKEN`; the token is not passed on to agents, generators or verification commands.

**Approve a builder.** `connect` prints a short code and waits. A maintainer opens **Organization settings ›
Builders** in Studio, finds the builder marked **Waiting for approval**, selects **Approve** and enters the code
the machine printed. The code is good for 15 minutes. A builder shown as **Registration expired** or **Declined**, or one whose
credential the CLI reports Studio no longer accepts, needs `cratis build connect --force` for a new code; a plain
`connect` reuses the stored registration. Approve only a builder you started yourself,
recognised by its code and the address it asked from; decline any other. `--no-wait` returns once the machine is
registered, and `cratis build run` waits for approval itself. Approving does not choose who builds: choose the
builder for the application or a slice in Studio.

**Keep it running.** From the clean clone, `cratis build service install <agent options>` installs the loop as a
user service; check it with `cratis build service status` and remove it with `cratis build service uninstall`. It
is a launchd agent on macOS and a systemd user unit on Linux, starts at sign-in and restarts 30 seconds after it
stops. On Linux it stops at sign-out unless lingering is on (`loginctl enable-linger`). Sign in interactively as
the service's OS user before installing. There is no Windows service; run `cratis build run` there.

## Write a generator or a kit for a builder

Edge case: only when you supply the program behind `--exec` or author a kit. The CLI still talks to
Studio, verifies, commits, pushes and reports.

A generator is any command. The CLI runs it through the shell in the project folder, once per build
order, with these environment variables:

| Variable | What it names |
| --- | --- |
| `STUDIO_BUILD_ORDER` | The order as JSON: the slices to build with their type, feature, specifications as acceptance criteria, hints and feedback. The order's Screenplay documents are in a `model` folder beside it |
| `STUDIO_BUILD_OUTCOME` | The file the generator writes its outcome to |
| `STUDIO_BUILD_PROMPT` | The order written out as a prompt, for a generator that hands it to a model |
| `STUDIO_BUILD_PROGRESS` | Optional and only when present: append one line per step to show activity in Studio. Never truncate or replace it |

The outcome is one JSON object:

| `kind` | Fields | Meaning |
| --- | --- | --- |
| `built` | `files`, `specifications`, `assumptions` | Code was written. `files` are project-relative paths; a folder covers everything under it. `specifications` are `{ "id", "result", "message" }` with `result` `passed`, `failed` or `notRun` |
| `nothingToDo` | none | The code already matches the order; nothing is committed |
| `blocked` | `reason`, `questions` | A person must answer before the slices can be built |
| `failed` | `error`, `retryable` | `retryable` is `true` unless stated; Studio offers the slice again while attempts remain |

- Exit `0` after writing the outcome. A non-zero exit, a missing outcome after the CLI's re-runs, or an
  unknown `kind` is reported as `failed`, retryable. When another attempt would fail the same way,
  write `failed` with `"retryable": false` and exit `0`.
- For `built`, the CLI commits only changed files that are listed in `files` (every change when `files`
  is empty) and that the kit permits. Anything else left over goes into a Git stash, never discarded.
- Make the generator idempotent: building the same order twice should report `nothingToDo`.

A kit is a folder with a `build-kit.yaml` manifest that describes the stack to agents and generators
alike. Without a kit a builder gets the backend of every slice type, may write anywhere and verifies
with `--verify` only. The manifest narrows that: `sliceTypes` (what Studio offers the builder),
`ui: true` (user interface orders too), `verify` (commands run before every commit), `permissions`
(paths that may be written and committed, commands an agent may run), `git` (branch and commit message
when Studio names none), `instructions`, `skills` and `prompt` (what an agent is told), and `scaffold`,
`requires` and `existingCodebase` (how `init` sets up a project). Check a kit with
`cratis build kit validate` before installing it.

## Work with Studio and Direct

| Command | What it does |
| --- | --- |
| `cratis studio fetch --context slice\|feature\|eventModel\|domain --id <id>` | Fetches the context of that part of a Studio model for an agent: slices, specifications, Screenplay and guidance. `--out` writes it to a file, `--no-guidance` leaves out the guidance |
| `cratis build run --modeling --board <id or address> --agent <agent>` | Connects your own coding agent to a Studio board's chat. It proposes and waits unless `--unattended` is given |
| `cratis direct login`, `status`, `use <tenant>`, `logout` | Signs in to Direct through the browser, shows the session, switches tenant, signs out |
| `cratis direct setup` | Signs in and registers the Direct MCP bridge in detected AI clients |
| `cratis direct mcp` | The stdio bridge an AI client runs to reach Direct's MCP server. `install`, `status` and `uninstall` manage its registration |

## Configure environments

| Command | What it does |
| --- | --- |
| `cratis env init [name]` | Creates an environment; `development` without a name |
| `cratis env select <name>` | Selects the environment for this user. The selection is local and never committed |
| `cratis env ls`, `cratis env rm <name>` | Lists or removes environments |
| `cratis env change-passphrase`, `cratis env change-secrets-provider` | Changes an environment's passphrase, or moves its secrets to another provider |
| `cratis config set <key> <value>` | Sets a plain value |
| `cratis config set <key> --secret` | Sets a secret, read from standard input or a hidden prompt |
| `cratis config`, `cratis config get <key>`, `cratis config rm <key>` | Lists, prints or removes values; secrets are masked |
| `cratis config --requires <model-path>` | Lists everything a model needs from the environment and whether each is set |
| `cratis config --missing <key-list>` | Lists only the keys the environment lacks |

Skill: `cratis-environments-and-secrets`.

## Inspect what runs

These commands read and change nothing.

| Command | What it does |
| --- | --- |
| `cratis context` | Manages the named Chronicle connections the other commands use |
| `cratis chronicle diagnose` | One health report: connectivity, observer states, failed partitions, recommendations, event-log tail |
| `cratis chronicle event-stores list`, `cratis chronicle namespaces list` | Lists stores and the namespaces of a store |
| `cratis chronicle events get`, `cratis chronicle events tail` | Reads events from a sequence, or its highest used sequence number (not a count) |
| `cratis chronicle event-types list`, `event-types show` | Lists registered event types, or shows one with its schema |
| `cratis chronicle streams closed list` | Lists closed stream scopes |
| `cratis chronicle observers list`, `observers show`, `failed-partitions list`, `failed-partitions show` | Shows processing state and failures |
| `cratis chronicle jobs list`, `jobs get`, `recommendations list` | Shows jobs and what the store recommends |
| `cratis chronicle projections list`, `projections show` | Shows projection definitions |
| `cratis chronicle read-models list`, `instances`, `get`, `occurrences`, `snapshots` | Shows read-model definitions, instances, replay history and snapshots |
| `cratis chronicle check-release` | Checks that a release is compatible with the server without registering anything |
| `cratis arc commands list --url <url>`, `cratis arc queries list --url <url>` | Lists the commands and queries a running Arc application exposes, with routes |

Skills: `cratis-chronicle-cli-operations` for the store, `cratis-platform-diagnose-slice` for tracing one
slice through these commands.

## Repair a running store

These change a running store. Run one only when the person asks for that repair on a named target, after
reading its current state with the inspection commands above.

| Command | What it does |
| --- | --- |
| `cratis chronicle constraints reindex` | Rebuilds unique and closing constraint indexes from an event sequence |
| `cratis chronicle streams closed reopen` | Repairs an exact manual stream closure |
| `cratis chronicle observers replay`, `replay-partition`, `retry-partition`, `retry-failed-partitions`, `fast-forward` | Reprocesses or skips events for an observer or one of its partitions |
| `cratis chronicle observers clear-quarantine`, `clear-partition-quarantine` | Lets a quarantined observer or partition run again |
| `cratis chronicle observers remove` | Removes an observer and everything kept for it |
| `cratis chronicle jobs stop`, `jobs resume`, `jobs delete` | Stops or resumes a job, or irreversibly deletes it and its retained state |
| `cratis chronicle recommendations perform`, `recommendations ignore` | Acts on or dismisses a recommendation |

Skill: `cratis-chronicle-cli-operations`.

## Options on every command

| Option | What it does |
| --- | --- |
| `-o`, `--output table\|plain\|json\|json-compact` | Selects the output format. Without it the CLI picks one from the terminal, so always pass it in a script or when parsing |
| `-q`, `--quiet` | For lists, prints only the identifier of each result, one per line. Other commands define their own quiet output |
| `-y`, `--yes` | Skips the confirmation prompt of a state-changing command; without it such a command fails when it cannot prompt. Set `CRATIS_NONINTERACTIVE=1` as well when a terminal-like host must never be prompted |
| `--debug` | Accepted everywhere. On a `cratis chronicle` command that connects, prints the resolved configuration, context, connection (credentials redacted) and output format to standard error before it runs. On any command, an unexpected failure prints its full exception instead of a short message |
| `--environment <name>` | Selects the project environment for this run, over `CRATIS_ENVIRONMENT` and `cratis env select`; `development` when none is set |

A command can narrow these: `cratis llm-context` prints JSON for the catalog, `--topic` and `--schema` whatever `-o` says, while `--index` follows the resolved format (compact JSON in an agent environment; `-o plain` forces text), an MCP server keeps standard output
for the protocol, and `cratis extension new` uses `-o` for its output folder.

## Commands kept in other skills

| Command group | What it is for | Skill |
| --- | --- | --- |
| `cratis context ...`, `cratis chronicle login`, `logout`, `auth status` | Saved Chronicle targets and sign-in | `cratis-chronicle-cli-operations` |
| `cratis chronicle users`, `applications`, `identities`, `subscriptions` | Who may connect to a store, whose identity events carry, and which events flow in from another store | `cratis-chronicle-cli-operations` |
| `cratis chronicle workbench` | Live terminal dashboard of a store | `cratis-cli-terminal-workbench` |
| `cratis extension new`, `verify`, `update`, `vendor` | Creating, checking, moving and vendoring extension packages | `cratis-screenplay-author-extension` |
| `cratis affected select`, `projects`, `run`, `replay` | Selecting the .NET tests a change can reach | `cratis-ci-pipeline-performance` |
| `cratis ai test` | Conformance fixtures for an AI corpus; can spend model quota | `cratis-ai-corpus-authoring` |
| `cratis init`, `get-started`, `version`, `release-notes`, `completions`, `report-error` | Project context for AI tools, setup status, versions, release history, shell completion, feedback | `cratis-chronicle-cli-operations` |

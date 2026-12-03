<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# CLI upgrades, templates and managed AI installation

## Contents

- Inspect the upgrade, not a remembered bundle
- Managed AI installation and MCP
- Deterministic AI checks versus harness behavior

This complements live-store operations; it does not grant permission to install
servers, change a repository or run quota-consuming agent sessions. For installing
the CLI, selecting the server and signing in, see [setup and target](setup-and-target.md).

## Inspect the upgrade, not a remembered bundle

Read the embedded release notes offline:

```bash
cratis release-notes --since <version> -o json
cratis release-notes --version <version>
```

`cratis update` displays the skipped releases after its update results.
`cratis new` uses the template set cached at `~/.cratis/templates`:
first use downloads from NuGet; offline use can reuse a complete cached set.
`cratis new cratis --language csharp --version <version>` selects a template version for one run without replacing the installed choice.
`cratis update` refreshes
compatible templates without downgrading or failing the CLI update when refresh
fails; `--no-templates` skips it. CLI and template versions are separate. Do not
silently enable scaffold scripts; preserve the template's `--allow-scripts`
choice. Multi-service orchestration still needs explicit per-store settings.

What `cratis update` changes beyond the CLI and the templates, and what it leaves alone:

- **Container images.** It pulls a newer Stage image or builder image only for a
  supported repository that already has an image with a numeric version tag on
  the machine, wherever that image came from. A repository with no local image,
  or with no tag that parses as a numeric version, is skipped.
- **Installation method.** The running .NET global tool installation and a
  detected Homebrew installation on macOS are updated by the command itself; a
  .NET local tool is not. `--version <version>` works only for the .NET global
  tool; on a detected macOS Homebrew installation it exits 5 and updates
  nothing. Any other native installation, including a Homebrew installation on
  Linux, is not updated: the command ignores `--version`, prints how to update
  it, still attempts the image and template refreshes, reports `updated: false`
  in `-o json`, and exits 0. Exit 0
  therefore does not prove a newer CLI, and on the automatic paths `updated` can
  reflect the expected version rather than a verified one. Confirm with
  `cratis version` from the executable you intend to use.
- **Existing applications.** Newer templates change the default set that the
  next `cratis new` uses. When `cratis new` acquires a template package, its
  `--version` overrides that pin (`*` requests the latest); `--template-path`
  uses the local package and bypasses package selection altogether. Newer
  templates never change an application that is already scaffolded.
- **Installed AI guidance.** It does not touch a Cratis-managed AI corpus
  installation in a repository. Run `cratis ai update` from each directory that
  contains `.cratis/ai.json`; it does not search parent directories, so from a
  subdirectory, or without that file, the command fails and asks for
  `cratis ai install`. What `cratis init` wrote is not such an installation.

For `cratis render` / `run`, use the `cratis-stage-render-slice` skill. The bundled renderer determines support;
a CLI upgrade can change admission, generated output and the default container
without changing the model. Never infer support from the ESM version alone or
edit generated output to force a match.

## Managed AI installation and MCP

`cratis ai install` records the selected profiles, harnesses and languages in
`.cratis/ai.json`. `cratis ai update` re-applies that selection; its own options
are only `--source`, `--force` and `--dry-run` (global options such as `--output`
still apply). Run `install` again to change the selection.
When stdin is redirected, install cannot prompt: pass `--profiles` and
`--harnesses` (`--languages` is optional), or it exits 5 and downloads nothing.
A CI job or agent session whose stdin is still a terminal can reach a prompt, so
redirect stdin for unattended runs.

```bash
cratis ai install --profiles <profile> --harnesses claude,copilot </dev/null
cratis ai update --dry-run
```

Both commands take whatever the corpus source currently holds; the installed
revision does not pin later runs. To reproduce a reviewed revision, pass
`--source <local Cratis/AI checkout>` or set `CRATIS_AI_SOURCE`, and use a fresh
checkout of the reviewed revision on every run. The CLI reads the corpus files
that match its layout and your selection from the working tree, not from a
recorded commit, so eligible untracked or ignored files are included and a clean
`git status` is not enough.

`.pi/agents` links to Pi-native corpus adapters when available. Do not
hand-edit generated adapters to restore missing tools; update the CLI/corpus.

Profile-selected servers in the corpus's `mcp-servers.json` are registered by `cratis ai install` / `update` in Claude Code, Copilot, Cursor,
Codex and OpenCode. Installation registers configuration; it does not start the
servers. Deselecting/uninstalling removes only unchanged owned entries. Foreign
or modified entries remain conflicts, even with force. Resolve a conflict by
intentionally renaming/removing your entry or disabling that server with
`mcpServers.<id>.enabled = false` in the project configuration; do not overwrite
it speculatively. In Pi, the native extension registers a selected server's tools on
demand: the model calls `cratis_enable_mcp` with the server id and the tools appear from
the next step. `mcpServers.<id>.eager = true` (Pi only, boolean) registers them at
session start instead. An invalid selected descriptor is reported
and skipped; successful guidance installation does not prove MCP availability.
Installing a server does not authorize its tools or commands.

## Deterministic AI checks versus harness behavior

Opt in with `cratis ai test`. Each fixture × harness uses a
fresh temporary workspace with the fixture's selected profiles/languages; the
invoking repository is unchanged. It is **not** a security sandbox: fixture
commands and harnesses still have host tools/authentication. Trust the source,
request the intended session/budget, and keep transcripts off unless needed.
The default fixture root is `conformance` inside the selected corpus's `Evaluations` directory, not the caller's working directory. `--fixtures` overrides that root; `--fixture` selects names, and `--harnesses claude,codex` narrows adapters.
`--output json` is this command's structured format, not proof of a passing run.

For install-only CI without a harness, credentials or model quota:

```bash
cratis ai test --source <corpus> --install-only --output json
```

This runs install-phase checks for declared harness ids (or the configured ids
when a fixture declares none), narrowed by `--harnesses`. Result-phase checks
stay `not_run`; no install checks means skipped, not behavioral conformance.
Normal mode rejects missing/modified installations unless corpus-source mode is
selected. `--source`/`CRATIS_AI_SOURCE` selects a trusted local corpus.

Fixtures require a non-optional result check even in install-only mode. File
checks choose one path/glob; an empty glob match fails. Install checks cannot be
commands. A result command uses `run: ["executable", "argument"]` with no implicit
shell and cannot also declare file path/glob/pattern fields. Invalid check shapes
are errors. Paths and links cannot escape the workspace.

A timeout kills the process tree; output is capped. Requested `--timeout` and
`--max-budget-usd` can lower, not raise, fixture limits. Claude enforces a spending
limit; Codex reports that bound `not_enforced`. Missing harnesses/credentials are
skipped with a reason, never passed. Exit 0 can mean all skipped or no selected
runs: inspect counts and `no fixtures ran successfully`. Exit 1 means fixture,
harness or check failures/errors; exit 2 means usage/install errors. Installed
file hashes, observed tool reads and check results are separate evidence levels;
unknown reads remain unknown. `--keep-transcripts` retains best-effort-redacted
temporary output; inspect it for secrets before sharing. Passing install checks
is not proof that an agent read or obeyed the guidance.

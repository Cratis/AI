# Installing and using the corpus

## Choose a profile

| Profile | Select it when |
| --- | --- |
| `cratis/application` | The repository builds an application on Cratis. Shared tasks route to the matching SDK guidance or explain a capability gap. |
| `cratis/engineering` | The repository is a Cratis library or tool. Installs platform skills and internal engineering guidance. With C# it includes .NET build, diagnostics, performance, Orleans, testing and refactoring skills. With Go, add `go` to `--languages`; without it the Go rules and Go skill references are not installed, and an update removes them. |
| `cratis/direct` | Add when new work should be recorded in Cratis Direct at the level that fits it, as a story, a single issue or a task on an existing issue, and delivered through its journey, and when the repository's decision records are kept in Cratis Direct (consulting, registering, syncing and proposing them; a person gives every verdict). |

`cratis ai profiles list` and `cratis ai profiles list --output json` both list every profile in this catalog. On CLI versions that support `--all`, it is optional here because no profiles are featured. Select specialist profiles by ID when needed. For example, .NET 11 migration is a separate opt-in (`cratis/engineering/dotnet/migrate-dotnet11`). Select `cratis/v2/application` explicitly for the mixed .NET and React walkthrough. See [how profiles compose](./corpus-migration.md#profiles). A major-version upgrade can have a temporary [migration profile](./migration-profiles.md).

## Install with the Cratis CLI

```bash
cratis ai install \
  --harnesses claude,codex,copilot,cursor,opencode,pi \
  --profiles cratis/application \
  --languages csharp,typescript
```

The CLI copies the selected skills and rules into `.cratis/ai`, creates the adapter links each selected harness reads, and records the selection in `.cratis/ai.json` and file ownership in `.cratis/ai.manifest.json`. With the CLI release that filters Copilot instruction copies, only copies for selected rules are installed. Earlier CLI releases can install Copilot copies of rules that the profile did not select.

| Command | Effect |
| --- | --- |
| `cratis ai status` | Shows the selection, the installed skills and any managed file that was edited. |
| `cratis ai update --dry-run` | Lists what an update would add, replace and remove. |
| `cratis ai update` | Applies it. Stops on an edited managed file unless `--force` is given. |
| `cratis ai uninstall` | Removes managed files and links. Leaves files it does not own. |

Add `--source <checkout>` to install from a local checkout of this repository instead of its default branch.

For a Cratis platform checkout, select `cratis/engineering` instead. For example:

```bash
cratis ai install --profiles cratis/engineering --languages csharp,typescript --harnesses copilot,pi
```

For a Go library, add `go` to the languages:

```bash
cratis ai install --profiles cratis/engineering,cratis/chronicle/client-go --languages go,markdown --harnesses copilot,pi
```

Arc Go libraries use `cratis/arc/go` instead of `cratis/chronicle/client-go`. Never select both for shared Go guidance.

## Automatic update pull requests

After each confirmed stable Cratis/AI release, the Publish workflow uses that release tag to plan corpus updates for Cratis repositories with a CLI-managed install. It reports the outcome for each repository. Only public repositories are updated, because the Cratis/AI run log is public; private repositories need their own private caller. The default is a dry run: no branches or pull requests are changed.

Consumers select delivery with `corpusUpdates.delivery` in `.cratis/ai.json`:

| Value | Delivery when writes are enabled |
| --- | --- |
| `pull-request` (default) | Open or refresh a `no-release` pull request from `cratis/ai-corpus-update`. |
| `release-candidate` | Prepare the update branch and comment on an open release-train pull request so its owner can fold the update in. If no train is open, wait for one. |
| `off` | Skip this repository. |

If an update stops on an edited managed file, review it locally with `cratis ai status` and `cratis ai update --dry-run`. Only use `cratis ai update --force` after reviewing what it would overwrite.

Before the first run, install the Cratis Automation GitHub App on the consumer repositories with Contents and Pull requests read/write and Metadata read. In Cratis/AI, create the `ai-corpus-updates` environment, allow deployments only from the `main` branch, and set the `CRATIS_AUTOMATION_APP_ID` variable and `AUTOMATION_APP_PRIVATE_KEY` secret there. Do not make the App key available at repository or organization scope to Cratis/AI. The release job runs only when the Cratis/AI repository variable `AI_CORPUS_UPDATES_ENABLED` is `true`; set it after the App and environment are in place, and every later release then runs a dry run.

Review a dry-run summary before enabling writes. For a canary or retry, run **Update Cratis AI Corpus Consumers** from `main`, supply `ai-version` without the `v` prefix, and set `repositories` to a small comma-separated list of repository names such as `Workflows,Fundamentals`. List only public repositories: the run log shows the names, and the workflow skips any name it cannot verify as public. Leave `apply` off to preview, then enable it for the canary. After reviewing that result, set the Cratis/AI repository variable `AI_CORPUS_UPDATES_APPLY` to `true` to enable writes on future releases. Leave `AI_CORPUS_UPDATES_CLOSE_SUPERSEDED` unset unless the automation should close proven superseded manual pull requests; this separate setting only takes effect when applying updates.

## Install for one harness

Claude Code, Codex, GitHub Copilot and Cursor can install the corpus as a plugin from the marketplace manifests in this repository. A plugin exposes every skill; it does not apply a profile.

Pi uses the published package:

```bash
pi install -l npm:@cratis/pi
```

`@cratis/pi` reads `.cratis/ai.json` when present and exposes the skills its profiles select. It stands down when the CLI already manages the repository.

## What a session sees

- `rules/general.md` is read in every session. It is one page.
- Other installed rules apply to matching paths. In a managed install, the selected profiles and languages determine which rules are installed. A rule with a `profile: cratis/<id>` selector needs a direct selection of that profile or a child; composing it is not enough.
- A skill is loaded when its description matches the task. Links between skills work within the same installation; a skill from another profile can be named as an optional handoff.

Two ways in:

- "Members must be able to borrow a book" in an application: `cratis-modeling-discover-timeline` identifies who acts and which event records the outcome, `cratis-modeling-design-event-model` cuts it into slices, and `cratis-platform-deliver-slice` implements one from command to screen.
- "Callers cannot tell a denied command from an invalid one" in Arc: `cratis-platform-contribute-change` locates the published contract and its focused check, and `cratis-platform-prepare-release-pr` writes the release note and picks the label.

## MCP servers

`.cratis/ai/mcp-servers.json` lists the servers a profile can add. `cratis/application` adds the Screenplay server through `cratis/screenplay`; `cratis/codescene` and `cratis/playwright` add theirs only when selected. No skill requires a server to be present.

# Cratis AI

This repository ships two things from one source of truth:

- **`Cratis.AI` (NuGet)** is the backend package: AI providers, pools, tiers,
  concurrency, conversations, agents, worker/harness scheduling, and usage.
  Add it with `dotnet add package Cratis.AI`; the
  [backend quick start](./Documentation/backend-quick-start.md) takes you to a first chat call,
  and backend documentation starts at [Documentation/index.md](./Documentation/index.md).
- **The Cratis AI corpus and tooling** are the skills and rules coding agents use
  when building with or contributing to Cratis, plus the tools that install and
  verify them.

## Which entry point do you need?

| You want to | Start here |
| --- | --- |
| Use the backend package in an application | [Backend quick start](./Documentation/backend-quick-start.md), then the [Documentation index](./Documentation/index.md) and [Architecture](./Documentation/architecture.md) |
| Give a repository the skills and rules | [Managed installation](#managed-installation) below |
| Use the corpus from a single harness | [Native plugins](#native-plugins) below |

## Standalone model discovery

Call `services.AddCratisAIModelDiscovery()` and resolve `ModelDiscovery` from dependency injection. Configure `Cratis:AI:Egress:AllowedOrigins` in the host and restart it after changing the policy. Each entry names an exact origin (scheme, host, and port), without a path, query, or fragment. An empty list allows no discovery requests and no requests through the [default reverse-proxy forwarding transport](./Documentation/reverse-proxy.md#allow-forwarding-to-the-backend).

Prefer HTTPS. To allow an HTTP endpoint or a private or local destination, add the exact origin and pin the permitted addresses using the entry's `Destinations` list. Pins accept exact IPs or CIDRs no broader than `/24` for IPv4 or `/64` for IPv6; some special-use ranges, including link-local addresses, are never permitted.

### Configure provider request timeouts

Set `Cratis:AI:Egress:RequestTimeout` to change the default timeout for guarded HTTP clients, including provider completions. Omit it to keep 100 seconds. Use a `TimeSpan` string such as `"00:06:30"` for six minutes and 30 seconds, or `"-00:00:00.001"` for no HTTP client timeout. Finite values must be positive and no greater than 2,147,483,647 milliseconds. Invalid settings prevent host startup. Restart the host to apply changes.

Caller cancellation and explicit per-operation deadlines, such as the model discovery timeout, still apply. Chat SDK and reverse-proxy streaming timeouts are unchanged.

### Hand off an endpoint to a child process

After `AddCratisAI`, resolve `Cratis.AI.Egress.OutboundOriginPolicy` from dependency injection. Before handing off an endpoint and its credential to a child process, have the host call `IsAllowed(uri)` on the exact URI the child will use. Refuse the hand-off if the URI cannot be parsed or the check returns `false`. The policy compares the canonical scheme, host, and port; it denies invalid URIs and denies all origins when no allowlist is configured.

This check does not bind a credential to the endpoint, resolve DNS, or enforce destination pins on the child's traffic. Use a network policy to restrict the child's own sockets.

### Claude subscription transport

Claude subscriptions use the official Claude Code CLI. Allow the exact `https://api.anthropic.com` origin in the deployment configuration to enable this transport. The CLI runs in a child process: its sockets are not checked by the guarded HTTP transport, even when the origin has destination pins. Apply host network policy to the child process if you need to restrict its destinations.

## Migrate worker launches

Docker and Kubernetes refuse a `WorkerJob` that has any `Secrets` entries or declares a `Provider` unless the host sets `Trust = WorkerTrust.Trusted` for that launch. Missing and unrecognized trust values do not confer trust. Classify the workload in host code, not from tenant input or an image tag or digest alone. Keep workloads that run untrusted code or can execute arbitrary instructions untrusted. Trust does not replace provider access or workspace and cache checks.

Handle `WorkerLaunchOutcome.UntrustedCredentialedWorkload` as a permanent refusal, not a retry. Leave untrusted workflows that need credentials unavailable until they can run without those credentials. Do not move credentials into environment variables, configuration files, ambient mounts, or caches to make the launch succeed. A credentialless job can still launch without trust.

## Repository layout

```text
.cratis/ai/          The corpus: skills, rules, profile catalog and installer manifest
Source/
  Harness.Setup/     Maintains this repository's own harness adapters
  Pi.Plugin/         Published @cratis/pi package
  ScreenplaySession/ Stack-neutral Screenplay guidance published as the session bundle
  Verification/      Corpus, catalog, package and guard checks
Evaluations/         Compiled examples that keep skill examples honest
.claude/ .github/ .agents/ .pi/ .cursor/ .opencode/   Harness adapters that link to .cratis/ai
```

There is one canonical corpus: `.cratis/ai`. Harness folders link to it,
including to the generated Copilot instruction copies.
`AGENTS.md`, `CLAUDE.md` and `.github/copilot-instructions.md` link to
[`.cratis/ai/rules/general.md`](.cratis/ai/rules/general.md), the one page every session reads.

## Managed installation

Start with the profile that matches the repository:

| Profile | For |
| --- | --- |
| `cratis/application` | Build an application on Cratis: model a business flow, choose SDK guidance, implement a slice, and verify its behavior. |
| `cratis/engineering` | Change a Cratis platform repository with the platform skills and internal engineering guidance, including .NET build and diagnostic skills for C#. |

The table recommends starting points; `cratis ai profiles list` lists every profile in this catalog. Select specialist profiles by ID, including `cratis/v2/application` for the mixed .NET and React walkthrough.

```bash
cratis ai install \
  --harnesses claude,codex,copilot,cursor,opencode,pi \
  --profiles cratis/application \
  --languages csharp,typescript
```

The CLI reads `.cratis/ai/manifest.json`, resolves the profile's skills through
`.cratis/ai/profile-catalog.json`, installs them in `.cratis/ai` and creates the
adapters each harness reads. It records hashes in `.cratis/ai.manifest.json`,
refuses to overwrite files it does not own, and stops an update or uninstall when
managed content was edited unless `--force` is used. For Copilot, use the CLI release that filters Copilot instruction copies: only copies for selected rules are installed.

[Installing and using the corpus](./Documentation/corpus-installation.md) covers
status, update, uninstall and what a session sees.
[Migration](./Documentation/corpus-migration.md) explains what changed and how
profile composition works.

## Native plugins

Claude Code, Codex, GitHub Copilot and Cursor can install the corpus as a plugin
from the marketplace manifests in this repository; `.cratis/ai/plugin.json` is the
Copilot plugin manifest. A plugin exposes every skill and applies no profile. The
`version` in these manifests is a manifest version, not the release version: change
it in all of them together; verification fails when they differ.

Pi uses the published package:

```bash
pi install -l npm:@cratis/pi
```

`@cratis/pi` reads `.cratis/ai.json` when present and exposes the skills its
profiles select; without the file it exposes every packaged skill. It stands down
when the CLI already manages the repository.

## Contribute

Review a change to a skill, rule, hook, MCP entry or adapter as you would review
code: it influences what coding agents execute in other repositories. Check any
package name, registry and install command against the intended upstream source.
`.github/CODEOWNERS` routes these paths to `@Cratis/core`.

[Authoring skills](./Documentation/authoring-skills.md) has the checklist a skill
must meet and the files that change with it.
[Compatibility](./Documentation/compatibility.md) lists the product releases the
skills were checked against.

```bash
corepack enable
yarn install --immutable
yarn workspace @cratis/harness-setup run check
yarn workspace @cratis/ai-verification run verify
```

Install once at the repository root; the workspaces share one `yarn.lock`.

## Release

`.github/workflows/publish.yml` is the only release workflow. It verifies
the corpus and packages, checks semantic release intent, uses
`cratis/release-action` to calculate the version after merge, and publishes
`@cratis/pi` when a release is requested by the merged pull request label.
Each release also attaches the Screenplay session bundle (`screenplay-session.zip`
and its `.sha256`) to the GitHub release; see
[Screenplay session bundle](Documentation/screenplay-session-bundle.md).
`.github/workflows/verify-pull-request-policy.yml` is a thin caller of the
organization pull-request policy gate. It checks release intent and fails a
release-bound pull request whose description would not publish as release
notes. The local PR-body checker recognizes this caller as well as the legacy
`verify-release-notes` and `verify-semver-label` callers.

## Acknowledgments

Event Modeling is the work of Adam Dymitruk; Martin Dilger's *Understanding
Eventsourcing* shapes much of the method the modeling and Screenplay skills teach.
This corpus has adapted material from
[agentic-engineer](https://github.com/Nebulit-GmbH/agentic-engineer) by Martin
Dilger and [Nebulit GmbH](https://nebulit.de), used with their explicit consent,
and from the MIT-licensed
[TrogonStack agentskills](https://github.com/TrogonStack/agentskills) by Straw Hat,
LLC.

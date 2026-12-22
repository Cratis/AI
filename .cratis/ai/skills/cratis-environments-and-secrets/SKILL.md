---
name: cratis-environments-and-secrets
description: Use when running cratis env or cratis config - creating or targeting a named project environment, storing, reading or rotating any environment setting or secret (Screenplay keys included, also from deploy scripts and CI), choosing a secrets provider, checking required keys before cratis run, or fixing a workflow that passed a secret as an argument or revealed it with --show-secret. Also before inspecting a live cluster, pod, deployment or CI log during diagnosis, to choose commands that print targeted fields rather than environment or secret values. Not for Chronicle server contexts or event-store selection; use cratis-chronicle-cli-operations instead. Not for a Screenplay rehearsal inside production (use cratis-screenplay-availability).
license: MIT
---

# Cratis environments and secrets

## Contents

- How environments work
- The secrets contract
- Default path
- Keys a model needs
- What cratis run does with an environment
- Choosing a secrets provider
- Capability catalog
- Verify
- Route near misses

## How environments work

The Screenplay model stays the same across deployments. Settings and secrets vary by
**named environment**: one `.cratis/environments/<name>.yaml` file beside the model.

- **Entries.** Values are plain, `secure:` (passphrase-encrypted, safe to commit) or `ref:` (vault
  reference, not the secret). These protect storage, not runtime delivery.
  See [file shape and vault naming](references/environment-file.md).
- **Project root.** Discovery walks up to the nearest `.cratis` folder (ignoring the one in the
  home folder), then the nearest Git root, then falls back to the starting folder. Environment
  commands and host-side extension registry lookup start from the current directory; `cratis run`
  resolves runtime values starting from the model's folder. Use the same project for both.
- **Names** are 1-64 characters: ASCII letters, digits, `.`, `_` and `-`, starting with a letter
  or digit, without `..`.
- **Not a rehearsal.** An environment configures one deployment. A Screenplay `rehearsal` is a
  stage a request selects inside production; declare it and its setting values in the model,
  not with `env init`.
- **The environment in effect**, in order of precedence: explicit `--environment` (`-e` where
  supported), `CRATIS_ENVIRONMENT`, the user's selection in `.cratis/local/selected-environment`,
  then `development`. The selection is local to this checkout; `env select` cannot override the variable.
  `cratis init`, `cratis env init`, `cratis env select` and a `cratis run` that writes local mail
  add `.cratis/local/` to `.gitignore`.
- **Creating does not select.** `env init` takes the target name as an argument; pass `-e <name>`
  on subsequent commands that resolve it. `config` exits `1` if that environment has no file.
- **Passphrase access is lazy after creation.** Storing, revealing or moving passphrase secrets
  may need it; presence checks and plain values do not.
- **No prompt without a person at a terminal.** When the terminal is not interactive, the CLI
  detects a coding-agent session, or `CRATIS_NONINTERACTIVE` is set, it never prompts: a command
  that needs a passphrase, a new passphrase, a secret value or a confirmation it was not given
  exits `5`. An agent hands such a command to the person to run in their own terminal, or relies
  on passphrase variables already set in its session.
- **Keys** are case-sensitive and must be nonblank, with no control characters.

This is not a Chronicle server context. On `chronicle` commands `-e` means `--event-store`; use
the long `--environment` there.

## The secrets contract

- **A secret enters only through stdin or the hidden prompt**, never as an argument (shell
  history and the transcript keep it).
- **Check presence without values.** Use `--requires`; `set` means the key exists, not that it
  is protected, resolvable or correct. Verify storage kind separately. An agent never runs
  `config get --show-secret` and never reads an unverified entry with `config` or `config get`:
  these print entries not stored as secrets, including misclassified credentials.
- **Keep credentials out of the conversation.** Have the operator enter secrets at a hidden
  prompt, or feed stdin from approved secret injection with command tracing off (CI form in
  [transcript safety](references/transcript-safety.md)); never ask for a paste into chat. Supply
  passphrases from an approved variable, file or hidden prompt, never inline or from a tracked
  file. Never reuse development credentials in production.
- **Rotate an exposed credential at its issuer.** Re-storing or moving it (`env change-passphrase`,
  `env change-secrets-provider`) changes only the stored copy.
- **Stop at a guard refusal.** Do not retry through a different command, file edit or tool to
  bypass it. Redact before archiving anything (same reference).

## Default path

Names in examples are illustrative. Start in the project containing the model. Choose one
explicit target for the whole operation, including commands given to an operator.

1. Create the target (`cratis env init staging`) if absent. The passphrase provider needs a new
   passphrase now; if none is supplied, the operator runs the command and confirms it at the hidden
   prompt. `cratis env ls -e staging` should list it as selected by the explicit option.
2. For a model with extensions, restore its locked contracts:
   `cratis extension restore --locked --root ./model -e staging`. Provision private registry
   credentials in that same environment first. Then run `cratis config --requires ./model -e staging`.
   Fix compile errors and unresolved contracts before relying on the list.
3. Set only known non-sensitive settings as plain values. For credentials, give the operator the
   exact secret commands with the target and project directory, not just the key names:

   ```bash
   cratis config set systems.Payments.accountId demo-account -e staging
   # In the operator's terminal, from the same project:
   cratis config set authentication.providers.GitHub.clientSecret --secret -e staging
   cratis config set secrets.PaymentKey -e staging
   ```

4. Re-run `cratis config --requires ./model -e staging` for presence, then check storage kinds and
   the proposed commit as described in Verify. For an intentional local mail pickup run, compare
   against the mail exception below; do not add dummy SMTP credentials to make the inventory pass.
5. Commit only verified environment files and never `.cratis/local/`. Run `cratis run ./model -e staging`
   in the foreground and check that the sandbox starts. If it does not, use missing-key or startup
   diagnostics, not a bulk dump of configuration.

## Keys a model needs

The keys come from the model's declarations; the convention is Screenplay's. Secrets marked
"secret" must be set with `--secret` - only `secrets.` keys become secrets automatically.

| Key | Kind | Required when |
|---|---|---|
| `authentication.providers.<Identity>.clientId` | setting | Every identity provider. `<Identity>` is the provider's `name` alias, else the provider name; renaming the alias renames the keys. |
| `authentication.providers.<Identity>.clientSecret` | secret | Every identity provider. |
| `authentication.providers.<Identity>.tenantId` | setting | `EntraId` providers. |
| `authentication.providers.<Identity>.authority` | setting | `OpenId` providers. |
| `onboarding.email.sender` | setting | The model declares `onboarding`. |
| `onboarding.email.server.host`, `.server.port`, `.server.username` | setting | The model declares `onboarding`. |
| `onboarding.email.server.password` | secret | The model declares `onboarding`. |
| `secrets.<Name>` | secret | The model declares `secret <Name>`; one value serves every system that maps it. |
| `systems.<System>.<setting>` | secret if the unmapped extension setting's contract says so | Supply an unmapped setting, or override a public `setting <name> = <literal>`. Use `secrets.<Name>` for a named-secret mapping, not a `systems.` override. |
| `extensions.registry.<host>.token` | secret | Use token authentication to fetch private extension packages. Host-side lookup happens on challenge; include a non-default port for host-side lookup only. |
| `extensions.registry.<host>.username` | setting | Supply a username for username/password authentication instead of a token. |
| `extensions.registry.<host>.password` | secret | Supply the password for that username. |
| `extensions.registry.<host>.bearer-realm-authority` | setting | Host-side OCI client only (`extension restore` and `run` admission): allow credentials to a trusted cross-authority token service at this exact HTTPS origin (no path or query); otherwise it is contacted anonymously. Not forwarded to Stage. |
| `extensions.npm.registry` | setting | Set an alternate npm registry for host resolution and Stage. Never embed credentials: the URL travels in Docker arguments. |

Model-side mistakes (a malformed or duplicate `secret` declaration, an unknown or unused secret,
an unknown or duplicate setting mapping, a literal on a secret setting, a secret on a public
setting) are compile errors, `PLAY0990` to `PLAY0997`; fix them in the model, not in the
environment.

## What cratis run does with an environment

For a model with `authentication` or extensions, `cratis run -e <name>` resolves values before
starting containers. A missing required key stops the run with key names and exit `5`; if the
file is absent, all applicable keys are missing. The CLI resolves required values plus provider
extras under declared identity prefixes, `systems.` and `extensions.` entries, and applicable mail keys.
Any protected value read must be unlocked through its provider.

- **Mail is opt-in.** If `onboarding.email.server.host` is present, onboarding needs all its
  mail keys and uses SMTP. Without a host, the run excludes mail requirements, reads the sender
  if set, and saves `.eml` files to `.cratis/local/mail`. Model presence reports still include
  declared onboarding mail requirements regardless of the host.
- **Auth and mail use files.** AuthProxy gets provider values and Stage gets mail values from
  separate read-only mounts, one value per file. In that stack Stage gets `CRATIS_ENVIRONMENT`
  and `CRATIS_SECRETS_DIRECTORY` for its files. Run directories and files use `0700` and `0600`
  respectively on Unix; those modes do not apply on Windows. Cleanup is best-effort: treat
  leftover directories and local mail as sensitive.
- **Stage extensions use variables.** `systems__<System>__<setting>` goes into a temporary
  Docker environment file when mapped to a named secret or declared secret by an unmapped setting's
  contract. Ordinary settings (including overrides of literals) go in Docker arguments even if
  stored using `--secret`. For a credential, use a secret contract and, for an explicit model
  mapping, a named secret; never put it in an ordinary override. Docker environment variables
  remain visible to privileged inspection. The environment file uses `0600` on Unix.
- **Stage registry forwarding** puts token/password and username in the same Docker environment
  file, but does not forward `bearer-realm-authority`. Do not rely on the host-side trust setting
  for Stage fetches. A multiline value in this file or a forwarded registry host with a port
  fails the run before containers start.

## Choosing a secrets provider

Default to **passphrase** for a team sharing an encrypted file. Choose a vault to keep secrets
out of the repository or manage them centrally. Give each project its own vault or prefix/path:
default names omit the project, so two projects sharing a vault, environment name and key
overwrite each other's secret. Set the provider at `env init`; migrate it with
`env change-secrets-provider`.

| Provider | Use when | Credentials come from |
|---|---|---|
| `passphrase` (default) | Secrets travel encrypted with the repository. AES-256-GCM; key from PBKDF2-SHA256 with a per-environment salt (600,000 iterations); each ciphertext is bound to its key. | `CRATIS_PASSPHRASE`, `CRATIS_PASSPHRASE_FILE`, or the hidden prompt. |
| `azurekeyvault://<vault>` | The team runs Azure Key Vault. `<vault>` is a name (`<name>.vault.azure.net`), a host or a URL; a `/<prefix>` replaces `cratis` in names; `azure-keyvault://` is an alias. | The default Azure credential chain: Azure CLI login, managed identity, workload identity. |
| `hashivault://<address>/<mount>[/<path>]` | The team runs HashiCorp Vault with a KV v2 mount. HTTPS; trust the origin (`VAULT_ADDR` or `~/.cratis/vault-trust.json`); `hashivault+http://` needs loopback and `CRATIS_VAULT_ALLOW_HTTP=1`. | `VAULT_TOKEN`, else `VAULT_ROLE_ID` + `VAULT_SECRET_ID`, else `VAULT_K8S_ROLE` with the token in `VAULT_K8S_TOKEN_FILE` (default: the pod's service-account token). The first one set is used; a failed login does not try the next. `VAULT_AUTH_MOUNT` overrides the auth mount only for an origin trusted through `VAULT_ADDR`; a trust-file entry's `authMount` wins. `VAULT_NAMESPACE` sets the namespace. |

## Capability catalog

`env` and `config` use exit `0` for success, `1` for environment/key not found, `3` for an
unavailable vault secret, `4` for a wrong passphrase (do not guess or retry in a loop), and `5`
for validation, including an untrusted vault origin or a rejected HashiCorp Vault login. An
unreachable HashiCorp Vault exits `10`. Common options:

- `-o/--output <table|plain|json|json-compact>` selects human or structured output.
- `-q/--quiet` selects reduced output where supported; it is **not** a redaction option.
- `--debug` requests CLI diagnostics; avoid it in transcripts because connection details may appear.

### Environments (`cratis env`)

| Command | What it does, and when |
|---|---|
| `env init [NAME]` | Create an environment (`development` without a name); exit `5` if it exists. Does not select it. The passphrase provider asks for the new passphrase here. |
| `env init [NAME] --secrets-provider <spec>` | Create it on a vault: `azurekeyvault://...` or `hashivault://...`. |
| `env select <NAME>` | Record this user's selection; exit `1` if the environment does not exist. |
| `env ls` | List environments: name, selected marker, provider, and what selected it (`Option`, `EnvironmentVariable`, `SelectionFile`, `Default`). |
| `env rm <NAME>` | Remove the file, clear a selection of it, and delete its `ref:` secrets from the vault. Asks to confirm; non-interactive runs need `-y/--yes` or exit `5`. |
| `env change-passphrase` | Passphrase provider only (exit `5` otherwise): re-encrypt every secret under a new passphrase and a new salt. Needs the current passphrase and a new one. |
| `env change-secrets-provider <spec>` | Move every secret to another provider (`passphrase`, `azurekeyvault://...`, `hashivault://...`). Reads through the current provider, writes through the new one; moving to `passphrase` asks for a new passphrase. Reports moved and removed counts and warnings. |

`env ls`, `env change-passphrase` and `env change-secrets-provider` act on the environment in
effect and take `-e/--environment`; `init`, `select` and `rm` take the name as an argument.

Provider moves can delete the old vault entry after saving the new file. This applies across
provider kinds, across different Azure hosts, and when a matching endpoint has a changed mount,
namespace or reference. Different HashiCorp endpoints are treated as possibly the same and the
old entry is retained; inspect warnings by name and verify separation before manual cleanup.
Do not migrate between DNS aliases of the same Azure vault: different hosts are treated as distinct.
If any cleanup fails, reread storage metadata before retrying; the new file may already be in place.

### Values and secrets (`cratis config`)

| Command | What it does, and when |
|---|---|
| `config` (or `config list`) | List keys and their values; entries stored as secrets show as `[secret]`. Only for known-safe configuration, never a bulk inspection of unverified files. |
| `config --requires <model>` | Default presence check. Compiles a `.play` file or model folder and lists keys, expected kind, status and description, never environment values. Exits `5` for missing keys, compile errors or unresolved contracts. Takes precedence over `--missing`. |
| `config --missing <path>` | Print only missing keys and exit `5` if any. For a model it does not report unresolved contracts; prefer `--requires` there. For an independent list, `.json` accepts an array of strings or an object with a `keys` array of strings; other key-list files accept one key per line, ignoring blanks and `#` comments. |
| `config set <KEY> <VALUE>` | Set only a non-sensitive value. Replacing a vault secret with a plain value deletes its old reference from the vault; omitting the value on a plain write exits `5`. |
| `config set <KEY> --secret` | Set a secret from stdin (trailing newline dropped) or a hidden prompt. An argument value or an empty value exits `5`. |
| `config set secrets.<Name>` | A named secret: always stored as a secret, with or without `--secret`, so it also rejects an argument value. |
| `config get <KEY>` | Read a value only after verifying it is non-sensitive. Plain entries print verbatim; entries stored as secrets print `[secret]`. Exit `1` if not set. |
| `config get <KEY> --show-secret` | Resolve and print a secret. The CLI does not check for a terminal, so redirected output and CI logs receive the value. For a person at their own terminal only; an agent never runs it. |
| `config rm <KEY>` | Remove a key; a `ref:` secret is deleted from the vault too, unless another key in this environment still references it. Exit `1` if not set. |

All `config` commands act on the environment in effect and take `-e/--environment`.

### Passphrase sources

| Source | Used for |
|---|---|
| `CRATIS_PASSPHRASE` | The current passphrase, first choice. |
| `CRATIS_PASSPHRASE_FILE` | A file holding the current passphrase (trailing newline dropped); a missing file exits `5`. |
| Hidden prompt | Last resort, interactive terminals only; otherwise the command exits `5`. |
| `CRATIS_NEW_PASSPHRASE`, `CRATIS_NEW_PASSPHRASE_FILE` | The new passphrase for `env change-passphrase`, a move to `passphrase`, and `env init`. Otherwise a prompt asks twice. Only `env init` falls back to `CRATIS_PASSPHRASE`/`CRATIS_PASSPHRASE_FILE` for it. |

### Other consumers

- `extension restore -e/--environment <name>` targets the named environment for host registry lookup.
- `extension restore --root <path>` selects the model folder only; registry credentials still come
  from the project containing the current directory, so run it from inside that project.
- `extension restore --locked` requires pinned references and never rewrites the lock; omit only
  when authorized to resolve and pin new references.
- `extension restore --source <folder|oci://host/prefix>` fetches from a vendored folder or mirror;
  use it only when the project has an approved alternate package source.
- `run -e/--environment <name>` targets registry lookup and runtime configuration. Use the model
  folder for extensions so the lock file ships with it. `--detach` is rejected for models with
  authentication, onboarding or extensions; use a foreground run for these.
- `screenplay environment [<path>]` (the Screenplay tool, not a `cratis` command) inventories
  model keys without checking an environment.
  Without extension contracts it cannot list unmapped `systems.` settings; use `config --requires`.
- `screenplay environment --format <text|json>` chooses the human-readable list (`text`, the
  default) or structured JSON for tools.
- Programmatic environment-file access is C#-only; see Reading environments in code in your
  language reference.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp); only the project's languages are installed.

## Verify

Recheck every target after a model rename. If `env` or `config` is absent, see If env or config
is missing in the environment file reference.

1. `cratis env ls -e <name>` shows the intended environment and source `Option`.
2. Run `cratis config --requires <model> -e <name>` for every target. Expect `0` for fully
   provisioned targets; for intentional pickup, only the mail keys may be missing.
3. Verify expected secrets are stored as `secure:` or `ref:` and plain entries are known to be
   non-sensitive. Check the working file before running; check the staged snapshot before committing.
   Use the metadata-only procedure in [transcript safety](references/transcript-safety.md), not raw
   file reads or patch output. Verify nothing under `.cratis/local/` is tracked or staged.
4. No secret-revealing command was run and no credential or passphrase was printed, recorded or
   staged. If exposure is suspected, stop and treat it as an incident rather than testing by printing.

## Route near misses

- Chronicle server contexts and operations: `cratis-chronicle-cli-operations`.
- Declaring `authentication` and `onboarding` in the model: `cratis-screenplay-authentication-and-onboarding`.
- Model `secret`, `setting` (including `setting … in <Rehearsal>`) and `activation` lines, or extension restore: `cratis-screenplay-author-extension`.
- Declaring a rehearsal: `cratis-screenplay-availability`.
- Proving a deployed host's Chronicle binding: `cratis-platform-configure-environment`.
- Running onboarding in a cluster: `cratis-onboarding-runtime`.

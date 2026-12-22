# Environment file

The CLI writes `.cratis/environments/<name>.yaml` by replacing it with a temporary file.
Commit it only after verifying storage kinds and checking that plain entries are non-sensitive.

```yaml
secretsProvider: passphrase
encryptionSalt: <base64>
encryption:
  kdf: pbkdf2-sha256
  iterations: 600000
  check: <base64>
config:
  authentication.providers.GitHub.clientId: <client-id>
  onboarding.email.server.host: mail.example.com
  authentication.providers.GitHub.clientSecret:
    secure: <base64>
```

| Entry | Meaning |
|---|---|
| `key: value` | A plain value. |
| `key: { secure: <base64> }` | A secret encrypted with AES-256-GCM by the passphrase provider (nonce, authentication tag and ciphertext). Bound to its key, so moving the ciphertext to another key fails. Safe to commit. |
| `key: { ref: <reference> }` | A secret kept in Azure Key Vault or HashiCorp Vault. The file holds only the reference. |

`secretsProvider`, `encryptionSalt` and `encryption` describe where secrets live. The salt is per
environment, so two environments with one passphrase get different ciphertext. `check` lets the
CLI detect a wrong passphrase (exit `4`) before it decrypts anything. A vault environment has
only `secretsProvider` and `config`. Do not edit these fields by hand; use
`cratis env change-passphrase` or `cratis env change-secrets-provider`.

A `secrets.` key is protected automatically by `cratis config set`; other keys need `--secret`
for protection. Inspect only key names and stored kinds, not raw YAML or patches; see Transcript safety
in the skill.

## Vault storage

Default names omit the project: two projects sharing a vault, environment name and key overwrite
each other's secret, and removing it in one deletes it for the other. Use a separate vault or prefix/path.

- **Azure Key Vault**: the readable prefix starts as `cratis-<environment>-<key>`. Characters other
  than ASCII letters and digits become `-`; the CLI trims and caps the prefix at 100 characters,
  then appends `-` and eight hex characters derived from the original environment and key. Use
  the stored `ref:`, not a guessed name. Authenticate to the vault before using the secret.
- **HashiCorp Vault**: KV v2 at `<path>/<environment>/<key>` inside the mount; `<path>` defaults
  to `cratis`. The file holds that path as `ref:`.
- **HashiCorp Vault login**: `VAULT_TOKEN`, else AppRole with `VAULT_ROLE_ID` and `VAULT_SECRET_ID`,
  else Kubernetes with `VAULT_K8S_ROLE` and the token in `VAULT_K8S_TOKEN_FILE` (default: the pod's
  service-account token). The first one set is used; a failed login does not try the next.
  `VAULT_AUTH_MOUNT` overrides the auth mount only for an origin trusted through `VAULT_ADDR`; a
  trust-file entry's `authMount` wins. `VAULT_NAMESPACE` sets the namespace.
- Removing a key (`cratis config rm`), overwriting a vault secret with a plain value, or removing
  the environment (`cratis env rm`) deletes the vault entry as well. Removing or
  overwriting one key keeps an entry that another key in the same environment still references.

## If env or config is missing

If `cratis env` or `cratis config` is not found, run `type -a cratis` (or `which -a cratis`) to
see every executable on `PATH`, check `cratis --help`, and correct `PATH` if it selects the wrong
executable. Do not edit an environment file because of a command-not-found error.

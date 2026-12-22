# C#: reading environments in code

## Contents

- Reading environments in code
- Project and file operations
- Value and secret operations
- Passphrase and provider adapters
- Failures

## Reading environments in code

Use `Cratis.Environments` in a .NET tool that needs to read or manage project environment files;
otherwise use `cratis env` and `cratis config`. Do not reopen the project file from a `cratis run`
consumer. The CLI delivers auth and mail values as mounted files and Stage extension settings
as variables. The extension contract and mappings, not the encryption at rest, decide which
settings use the Docker environment file instead of Docker arguments.

```csharp
using Cratis.Environments;
using Cratis.Environments.Secrets;

var environments = ProjectEnvironments.Discover(Directory.GetCurrentDirectory());
var selected = environments.Resolve("staging");
var environment = ProjectEnvironment.Open(environments, selected.Name, PassphraseSources.FromEnvironment());

var clientId = await environment.GetValueAsync("authentication.providers.GitHub.clientId");
var clientSecret = await environment.GetValueAsync("authentication.providers.GitHub.clientSecret");
```

To check the result, `selected.Source` shows what chose the environment. `GetValueAsync` returns
`null` for a key that is not set. A secret value is decrypted or fetched from the vault. Keep it
in memory only: never log it, put it in an exception message, or write it to a tracked file.

## Project and file operations

| Member | What it does, and when |
|---|---|
| `ProjectEnvironments.Discover(start)` | Find the project root from a folder, as the CLI does. Default entry point. |
| `ProjectEnvironments.ForProject(projectRoot)` | Use a root the tool already knows. |
| `Resolve(explicitName)` | The environment in effect: the name passed (a tool's own option), else `CRATIS_ENVIRONMENT`, else the selection file, else `development`. Returns `SelectedEnvironment(Name, Source)`. `Source` is `Option`, `EnvironmentVariable`, `SelectionFile` or `Default`. |
| `ProjectRoot` | Identify the resolved project before reading or writing. |
| `EnvironmentsDirectory` | Locate the directory holding environment documents. |
| `SelectionFile` | Locate the local selection file for diagnostics. |
| `PathFor(name)` | Get the YAML path for a validated name without loading values. |
| `List()` | List the names with environment files. |
| `Exists(name)` | Test whether the named file exists. |
| `Load(name)` | Parse the file as an `EnvironmentDocument`; does not unlock secrets. |
| `Save(name, document)` | Replace the stored document without resolving values or doing vault cleanup; prefer `ProjectEnvironment` mutations for ordinary use. |
| `Select(name)` | Record the local selection and make sure it is ignored. Check `Exists` first; this library method only validates the name. |
| `EnsureLocalIgnored()` | Add `.cratis/local/` to `.gitignore` if not already covered; returns whether it changed the file. |
| `Delete(name)` | Delete the file and clear a matching local selection. Leaves vault entries untouched; for an authorized full removal, use `cratis env rm` or remove references first via `RemoveAsync`. |
| `EnvironmentYaml.Parse(yaml)` | Read an in-memory YAML document, for example a staged snapshot. |
| `EnvironmentYaml.Write(document)` | Render file content in memory when a tool owns serialization. Never log the result. |
| `EnvironmentName.IsValid(name)` | Check a prospective name. |
| `EnvironmentName.Validate(name)` | Require a valid name or throw. |

## Value and secret operations

| Member | What it does, and when |
|---|---|
| `ProjectEnvironment.Open(environments, name, passphrase)` | Open an existing environment. Does not ask for a passphrase until needed. |
| `ProjectEnvironment.Create(environments, name, providerSpec, passphrase)` | Create an environment. `providerSpec` takes the same forms as `--secrets-provider`; `null` means `passphrase`, which asks for the new passphrase at once. Fails when the environment exists. Does not select it. |
| `Name` | Identify the environment whose document is open. |
| `Document` | Access the stored `EnvironmentDocument`: `SecretsProvider`, `EncryptionSalt`, `Kdf`, `EncryptionCheck` and `Config`. Do not print it; for metadata checks emit only known keys and kinds. |
| `Provider` | Get the parsed `SecretsProviderSpec` (`Kind`, `Target`, `Text`), not the provider client. |
| `Keys` | Enumerate stored key names without resolving them. |
| `GetEntry(key)` | Get the stored `ConfigEntry(Kind, Value)` or `null`. Inspect only `Kind` (`Plain`, `Secure`, `Reference`) or `IsSecret`, not `Value`; plain entries can hold misclassified credentials. |
| `GetValueAsync(key)` | One value, with secrets decrypted or fetched; `null` when unset. |
| `GetAllAsync()` | Every key with its value resolved. Unlocks every secret, so prefer `GetValueAsync` for the keys you need. |
| `SetAsync(key, value, secret)` | Store a value. `secret` alone decides: a `secrets.` key is not made secret automatically as `cratis config set` does. Replacing a vault secret deletes the old vault entry unless another key in this environment still references it. |
| `RemoveAsync(key)` | Remove a key, deleting its vault entry for a `ref:`; `false` when it was not set. |
| `ChangePassphraseAsync()` | Re-encrypt under a new passphrase and salt; returns the count. Passphrase provider only, otherwise it throws. |
| `ChangeSecretsProviderAsync(providerSpec)` | Move all secrets to another provider and return the moved count; requesting `passphrase` on a passphrase environment rotates its passphrase. |
| `SecretsRemoved` | Count vault entries removed during the provider move. |
| `SecretRemovalWarnings` | Report references retained when the stores might be the same. Treat warnings as metadata to review before sharing. |

Pass the caller's `cancellationToken` to asynchronous operations. These are not transactional
with the vault: `SetAsync`, `RemoveAsync` and provider migration can save the changed file, then
fail or be cancelled during old-entry cleanup. Reload the file and verify the vault metadata
before retrying; an exception does not imply rollback.

## Passphrase and provider adapters

| Source | Use |
|---|---|
| `PassphraseSources.FromEnvironment()` | Default. `CRATIS_PASSPHRASE`, else the file in `CRATIS_PASSPHRASE_FILE`. A new passphrase comes from `CRATIS_NEW_PASSPHRASE(_FILE)`, else the current one. |
| `PassphraseSources.FromEnvironment(newFallsBackToCurrent: false)` | Changing the passphrase or moving to `passphrase`: the new one must be given explicitly. |
| `PassphraseSources.FromEnvironment(fallback)` | Ask an `IPassphraseSource` of your own (for example a hidden prompt) when the variables are unset. Implement `GetPassphrase()` and `GetNewPassphrase()`. |
| `PassphraseSources.Fixed(passphrase, newPassphrase)` | Supply passphrases already held in memory. If the new one is omitted, it reuses the current one; supply a distinct one for a rotation. Never embed real values in source. |
| `Create(..., kdf: ...)` | Ignored: new environments always use `KdfParameters.Default` (PBKDF2-SHA256, 600,000 iterations). |
| `Create` or `Open` with `keyVault:` | Inject an Azure adapter implementing `IKeyVaultSecrets`: `SetAsync`, `GetAsync` (value or `null`) and `DeleteAsync`. |
| `Create` or `Open` with `vaultHandler:` | Ignored: HashiCorp Vault requests use the provider's own transport with redirects disabled. |
| `SecretsProviderSpec.Parse(text)` | Validate a provider specification and get its kind, target and normalized text; prefer the ordinary `ProjectEnvironment` API for reads and writes. |
| `SecretsProviders.Create(...)` | Construct a provider directly from the environment, document, passphrase source and optional vault adapters; an overload accepts the parsed spec. |
| `ISecretsProvider.StoreAsync(key, value)` | Produce a protected `ConfigEntry` when implementing a tool that manages its own document persistence. |
| `ISecretsProvider.ResolveAsync(key, entry)` | Resolve a protected entry for an authorized consumer. |
| `ISecretsProvider.RemoveAsync(key, entry)` | Delete the vault material associated with a reference without changing the file. |

## Failures

The CLI maps the following library exceptions when handling environment commands. I/O, vault
cleanup and cancellation can also fail; never publish exception text or nested diagnostics
without privately checking for credentials.

| Exception | Cause | CLI exit code |
|---|---|---|
| `EnvironmentNotFoundException` | No file for the environment. | `1` |
| `InvalidEnvironmentNameException` | The name breaks the naming rules. | `5` |
| `InvalidPassphraseException` | Wrong passphrase, found before anything is decrypted. Do not retry in a loop. | `4` |
| `SecretNotAvailableException` | A vault could not supply or store a secret. | `3` |
| `EnvironmentException` | Anything else: no passphrase available, a missing passphrase file, an unknown provider, an existing environment. | `5` |

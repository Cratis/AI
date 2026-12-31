# Secret store

Read this when a client must store values the kernel presents to other systems, such as the API key an external service operation sends, or when choosing where those values are kept.

A secret is a named value a client writes and the kernel reads only when it builds a request. It is not a credential registered with an external service (those are part of the service definition and encrypted at rest) and not compliance data. The kernel's environment is not a place for application secrets, so an operator never needs to redeploy the kernel to change one.

## Behavior

- **Write-only.** No query, Workbench view, CLI command or client method returns a value. A client can list the names, scopes and when each was last set. To change a secret, set it again; to retire it, remove it. A value never appears in an event, a read model, a log or an error message.
- **Scopes.** Namespace, event store and global; the narrowest that holds the name wins, and an event store never sees another's secrets. Setting an event store or namespace secret needs the access that manages the store; a global secret needs an administrator, enforced when `authentication.enforceAdministratorPolicyForOperations` is set (until then the kernel logs what it would refuse).
- **Limits.** A name is 1 to 200 letters, digits or `-` `_` `.` `@` `:`. A value is at most 65,536 characters.
- **Use.** An external service operation names secrets for header and body values. A service naming a secret that is stored in no scope is refused at registration; a name holding `{key}` is checked when the request for an instance is built.

## Where secrets are kept

The secret store follows the compliance key storage decision and has no setting of its own.

| Configuration | Where secrets are kept |
| --- | --- |
| No `compliance.encryption.storage`, or one that is not a vault | The configured database, each value encrypted with the [encryption certificate](network-and-tls.md) and bound to its event store, namespace and name |
| `compliance.encryption.storage.type` is `vault` | HashiCorp Vault, in the KV v2 mount the keys use, beneath `k1/~secrets` |
| `compliance.encryption.storage.type` is `azure-key-vault` | Azure Key Vault, as secrets named `chronicle-s1-<scope>-<digest>` |

- In the default store a production kernel must have an encryption certificate, or setting a secret fails. A rotation keeps working: a value written with a previous certificate is read with it and written again with the active one the next time it is set.
- In a vault the vault's own encryption and access policies apply and nothing is encrypted with the kernel certificate. Pass the vault token through the environment, never `chronicle.json`.
- Moving to or from a vault does not copy secrets: set them again after changing the configuration. Removing an event store does not remove its secrets from the default database store; remove them first. Removing a service does not remove its secrets.
- Back the secrets up with the storage that holds them, and keep every certificate that protected them.

Done when a client can list the expected names, a registered service naming one is accepted, and a request using it succeeds without the value appearing in any log.

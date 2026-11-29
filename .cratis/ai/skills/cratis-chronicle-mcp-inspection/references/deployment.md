<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Chronicle MCP deployment and denials

## Registration and target

The product documents Docker/stdio launch using `docker run -i --rm`, passing
`Cratis__Chronicle__Mcp__ConnectionString` into the container. Use a verified
image/version and your harness's stdio registration shape, only when setup is
requested. The registry identity is `io.github.Cratis/chronicle-mcp`, but
the registry descriptor can lag the release; do not treat its version or image as an image pin.

`cratis ai` installs complete, profile-selected descriptors for harnesses with a supported adapter. The corpus catalog includes Screenplay, CodeScene and Playwright, not Chronicle or Studio. Selecting a Chronicle profile does not launch this server. Native Pi registration is separate from those CLI harness adapters; confirm the configured server with `tools/list` before requesting a read.

The first nonempty connection string wins:

1. The MCP `ConnectionString` option. Set it through `Cratis__Chronicle__Mcp__ConnectionString` or in the file selected by `--config /absolute/path` (or `CHRONICLE_MCP_CONFIG`). Environment options override the file. The server does not load `appsettings.json` automatically.
2. `CHRONICLE_CONNECTION_STRING`.
3. The server from the selected CLI context (the active context unless `Context` is set). This requires `UseCliConfiguration=true` and an absolute `CliConfigurationPath` visible to the MCP process.
4. `chronicle://localhost:35000`, only if `UseDevelopmentCredentials=true`. With no match, connection resolution fails.

Both opt-ins default to `false`. A selected destination still needs usable credentials. The event store and namespace resolve from
explicit options, then the selected CLI context if enabled, then `default` and
`Default` respectively. Keep credentials in a secret store or environment,
never committed configuration. Profile/policy settings do not fall back to CLI
contexts or development credentials.

## Mutation policy

All settings are under `Cratis:Chronicle:Mcp` (environment prefix
`Cratis__Chronicle__Mcp__`). `Profile=ReadOnly` is the default. `Profile=Mutation`
requires `Authorization.Principal`, a future `Authorization.ExpiresAt` and
`Authorization.Grants` with a matching principal. Each grant names `Principal`,
`EventStore`, `Namespace`, `Operations` and `Targets` (job-id strings).
Unknown profiles, invalid grants and operation wildcards prevent startup.

Matching is ordinal, case-sensitive and exact; all dimensions must match the
same grant. `*` is allowed for store, namespace and target only, never principal
or operation. Prefer narrow grants. Omitted scope uses the same configured
defaults as the tool. Chronicle credentials do not grant MCP mutation rights.

Every mutation rechecks policy, expiry and `RevokedPrincipals`. Reloadable JSON
changes take effect on the next call; environment changes require restart.
Changing the registered tool set requires restart. .NET merges arrays across
configuration sources; an environment override does not remove existing JSON
grants. Use one unambiguous source for authorization lists.

## Denials

A denial returns `isError: true` and identical JSON in structured content and a
text block, for example:

```json
{"error":{"code":"not_authorized","operation":"stop_job"}}
```

| Code | Meaning |
| --- | --- |
| `bad_request` | missing or invalid target (`jobId` must parse as Guid) |
| `not_authenticated` | missing deployment principal |
| `policy_invalid` | malformed/unbindable policy or current profile no longer permits mutations |
| `policy_expired` | missing or reached expiry |
| `principal_revoked` | deployment principal revoked |
| `not_authorized` | no matching grant |
| `chronicle_denied` | Chronicle gRPC PermissionDenied/Unauthenticated, including on reads |

Mutation checks run in table order through `not_authorized`, first failure wins;
`chronicle_denied` occurs only after reaching Chronicle. The envelope/log omits
scope, target, principal, credentials and exception text.
Never turn a denial into success or widen policy automatically.

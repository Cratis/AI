<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Chronicle MCP deployment and denials

## Registration and target

When setup is requested, configure the harness to run `docker run -i --rm -e Cratis__Chronicle__Mcp__ConnectionString cratis/chronicle-mcp:latest` over stdio. Supply the connection through the launching process's protected environment, not a literal in committed config. The registry identity is `io.github.Cratis/chronicle-mcp`. Verify the approved image and query `tools/list` to confirm the intended profile.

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
`Cratis__Chronicle__Mcp__`). Keep `ReadOnly` for inspection. Choose `Mutation` only for an authorized job-control deployment. Supply dedicated, least-privilege `ClientId` / `ClientSecret` credentials, a short future `Authorization.ExpiresAt` (ISO 8601 with `Z` or an explicit offset), and `Authorization.Allowlist` entries with `EventStore`, `Namespace` and `Operations` (for example `["stop_job"]`). An entry matches the exact, case-sensitive store, namespace and operation together. It allows every job GUID in that scope. Do not use scope wildcards when a specific scope is known; operation wildcards are invalid. The effective Chronicle credentials identify the process's application, not a human, and do not themselves authorize an MCP mutation. Mutation rejects development credentials by default.

For an existing deployment that needs explicit job targets or principal revocation, the deprecated `Authorization.Grants` policy still supports `Principal`, `EventStore`, `Namespace`, `Operations` and `Targets`. It also requires `Authorization.Principal`; selectors are labels, not authenticated identities. `Authorization.RevokedPrincipals` denies matching selectors. Where both policies are configured, both must permit the call. Do not replace targeted grants with a broader allowlist by accident.

Every mutation rechecks policy and expiry. Restart the shipped stdio server after changing its explicit config file, environment or registered profile. Use one configuration source per authorization list: environment entries merge with rather than replace file entries.

## Denials

A denial returns `isError: true` and identical JSON in structured content and a
text block, for example:

```json
{"error":{"code":"not_authorized","operation":"stop_job"}}
```

| Code | Meaning |
| --- | --- |
| `bad_request` | missing or invalid target (`jobId` must parse as Guid) |
| `not_authenticated` | missing legacy local policy selector |
| `policy_invalid` | malformed/unbindable policy or current profile no longer permits mutations |
| `policy_expired` | missing or reached expiry |
| `principal_revoked` | legacy local policy selector revoked |
| `not_authorized` | allowlist or legacy policy did not permit the call |
| `chronicle_denied` | Chronicle gRPC PermissionDenied/Unauthenticated, including on reads |

Mutation checks run in table order through `not_authorized`, first failure wins;
`chronicle_denied` occurs only after reaching Chronicle. The envelope/log omits
scope, target, principal, credentials and exception text.
Never turn a denial into success or widen policy automatically.

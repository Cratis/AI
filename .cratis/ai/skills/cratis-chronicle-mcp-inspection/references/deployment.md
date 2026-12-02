# Chronicle MCP deployment and denials

## Contents

- Registration
- Target and credentials
- Mutation policy
- Model catalog
- Denials

## Registration

The server runs as the `cratis/chronicle-mcp` container image and speaks MCP over stdio. Register it in the harness's own MCP configuration. `cratis ai` does not register or start it, and neither does installing a skill or selecting a Chronicle profile: manual registration is a separate setup action, done only when explicitly requested. A registration that runs the container, passing settings through from the launching environment rather than writing secrets into committed configuration (names are illustrative):

```json
{
  "servers": {
    "chronicle": {
      "type": "stdio",
      "command": "docker",
      "args": [
        "run", "-i", "--rm",
        "-e", "Cratis__Chronicle__Mcp__ConnectionString",
        "-e", "Cratis__Chronicle__Mcp__ClientId",
        "-e", "Cratis__Chronicle__Mcp__ClientSecret",
        "-e", "Cratis__Chronicle__Mcp__EventStore",
        "cratis/chronicle-mcp"
      ]
    }
  }
}
```

A connection string alone is not enough unless it embeds credentials. In `ReadOnly` the server starts and lists its tools without resolving the connection, so a missing destination, missing credentials or an unreadable CLI configuration file surfaces as an error on the first tool call; `Mutation` resolves the connection at startup and refuses to start when it cannot. On macOS and Windows a kernel on the host is reached from the container at `host.docker.internal`, not `localhost`. The container has its own filesystem: mount a CLI configuration file or model catalog directory read-only if the server must read it. After registering, request `tools/list` and call `get_server_version` to confirm the profile and the connection.

Configuration comes only from environment variables and, optionally, one JSON file selected by `--config /absolute/path.json` (or `CHRONICLE_MCP_CONFIG`; the argument wins). An environment variable overrides only the matching file key; it does not replace a list, because list entries merge by index across sources. Define each authorization list in one source. A selected file must exist and contain valid JSON, or the server does not start. The only accepted argument is `--config` followed by an absolute path; any other argument, including a `--Section:Key=value` override, fails startup, so set such values in the file or in an environment variable named by the setting's full key with `__` between segments: `Cratis__Chronicle__Mcp__<Option>` for MCP options, `Logging__LogLevel__Default` for the log level. No `appsettings.json` is discovered from the working directory, relative paths are rejected, and the file is read once at startup: restart the server after changing the file, the environment or the profile.

## Target and credentials

The first nonempty connection string wins:

1. The `ConnectionString` option.
2. The `CHRONICLE_CONNECTION_STRING` environment variable.
3. The server of the selected CLI context (the active one unless `Context` is set), only with `UseCliConfiguration=true` and an absolute `CliConfigurationPath` the process can read. A missing or malformed file is an error.
4. `chronicle://localhost:35000`, only with `UseDevelopmentCredentials=true`.

With no match there is no connection: the first tool call fails in `ReadOnly`, and startup fails in `Mutation`. The default event store and namespace resolve from the `EventStore` and `Namespace` options, then the selected CLI context, then `default` and `Default`.

Credentials resolve in this order, first match wins:

1. Credentials embedded in the connection string.
2. `ApiKey`, or a complete `ClientId` and `ClientSecret` pair. A partial pair is rejected.
3. The CLI context's login token, only when it expires more than one minute from now, the context's `tokenServer` equals the connection's single host and port (no SRV discovery or load balancer), and the connection uses TLS with validation (set `skipTlsValidation=false` explicitly, because the client's default is permissive).
4. The CLI context's client credentials, only when the context also names a server and that server resolves to the same host and port as the connection. Context credentials are never sent to another destination.
5. The development credentials, only with `UseDevelopmentCredentials=true`.

Client-credential tokens are cached per destination, context and client under `~/.cratis/mcp/tokens`, separate from the CLI's cache; SRV, multi-host and load-balanced connections skip the disk cache. These credentials identify the server process as a Chronicle application, not a human, and do not by themselves authorize an MCP mutation. Keep them in a secret store or the launching environment.

## Mutation policy

Keep `ReadOnly` for inspection. Choose `Mutation` only for a deployment an operator has authorized for job control, with:

- Dedicated, least-privilege `ClientId` and `ClientSecret`. API keys and reused CLI login tokens are accepted with a deprecation warning. Development credentials are refused unless `Authorization.AllowDevelopmentCredentials=true`, which warns on every start; keep that to isolated local use.
- `Authorization.ExpiresAt`: a future ISO 8601 timestamp with `Z` or an offset. A date more than 90 days ahead warns; keep it short.
- `Authorization.Allowlist` entries, each with `EventStore`, `Namespace` and `Operations` (exact tool names such as `stop_job`). An entry permits every job in its scope.

```json
{
  "Cratis": {
    "Chronicle": {
      "Mcp": {
        "Profile": "Mutation",
        "Authorization": {
          "ExpiresAt": "<UTC timestamp a few days ahead, ending in Z>",
          "Allowlist": [
            { "EventStore": "Shipping", "Namespace": "tenant-a", "Operations": [ "stop_job", "resume_job" ] }
          ]
        }
      }
    }
  }
}
```

As environment variables the same entry is `Cratis__Chronicle__Mcp__Authorization__Allowlist__0__EventStore`, `...__0__Namespace` and `...__0__Operations__0`. Configuration sources merge list entries rather than replacing them, so keep each list in one source.

Matching is exact and case-sensitive across store, namespace and operation together. `*` matches any store or namespace and logs a warning; it is never valid for an operation, so a new mutating tool is never granted implicitly. A call that omits store or namespace is checked against the configured defaults the tool would use. An unknown profile or an invalid policy (empty allowlist, blank scope, missing, unknown, read-only or wildcard operation, missing expiry) prevents startup; a valid policy that does not match refuses only that call. Policy and expiry are evaluated on every call.

An existing deployment may carry the deprecated legacy policy (`Authorization.Principal`, `Grants` with `EventStore`, `Namespace`, `Operations` and job `Targets`, `RevokedPrincipals`); it warns on every start. `Mutation` needs an allowlist, a legacy policy or both; with neither, startup fails. With only a legacy policy, a call must match a grant for `Principal` that covers its store, namespace, operation and job. With both, a call must satisfy both. Do not write new policy with the legacy form, and do not remove it without the operator, because replacing it with an allowlist drops its per-job target and revocation limits.

## Model catalog

The catalog lets `audit_screenplay_conformance` callers select an operator-published Screenplay model by name. It is off by default; inline audits work without it.

```json
{
  "Cratis": {
    "Chronicle": {
      "Mcp": {
        "ModelCatalog": {
          "Roots": { "release": "/models/checkout" },
          "Models": [
            { "Name": "Checkout", "Root": "release", "Entry": "application.play", "Files": [ "application.play", "payments/pay.play" ] }
          ]
        }
      }
    }
  }
}
```

- **Manifests.** Declare `Models` as an indexed array of entries with an explicit `Name` (as environment variables, `...__ModelCatalog__Models__0__Name`), never as an object keyed by name. Up to 16 root aliases and 64 models; names and aliases are 1–64 ASCII letters, digits, `_` or `-`, case-sensitive, and must not differ only in case.
- **Files.** `Entry` is a root-level file that is also listed in `Files`. `Files` lists every file (1–16) as distinct relative `.play` paths with forward slashes, at most 16 components and 240 characters, without `.`, `..`, wildcards or absolute paths. Every listed file must be reached from `Entry`; imports resolve only against the manifest, and rooted, traversing, unmatched or domain imports and system extensions are refused. Nothing is discovered.
- **Platform.** Catalog reads need Linux x64 or arm64 with a kernel and seccomp policy that allow `openat2`. Each root is an absolute path other than `/`, and neither it nor its ancestors may be a symlink. Files must be regular files on a local filesystem (not NFS or FUSE), not reached through symlinks or nested mounts.
- **Roots.** Mount an operator-controlled directory read-only at each root, preferably a read-only snapshot: pinning a directory does not freeze its contents or prove their provenance. Never publish from a shared writable directory.
- **Startup.** Settings and roots are captured at startup. One invalid manifest, name or root, a root that cannot be opened, or an unsupported platform makes the whole catalog unavailable (`conformance_catalog_unavailable`); correct it and restart.
- **Visibility.** Every caller allowed to run audits, in either profile, can select every published name. Publish only models every such caller may read.

## Denials

A refusal returns `isError: true` with the same JSON in structured content and a text block, for example:

```json
{"error":{"code":"not_authorized","operation":"stop_job"}}
```

| Code | Meaning |
| --- | --- |
| `bad_request` | Missing or invalid target; `jobId` must be a GUID |
| `not_authenticated` | A legacy policy is present without `Authorization.Principal` |
| `policy_invalid` | The policy is malformed, or the profile does not permit mutations |
| `policy_expired` | `ExpiresAt` is missing or has passed |
| `principal_revoked` | The legacy policy revoked its principal |
| `not_authorized` | No allowlist entry (or legacy grant) matched the call |
| `chronicle_denied` | Chronicle rejected the credentials or permission, on any tool including reads |

Checks run in table order through `not_authorized`, and the first failure wins; `chronicle_denied` comes only after the call reaches Chronicle. The error omits scope, target, principal, credentials and exception text. Report a denial as it is; never retry with a wider policy, another profile or other credentials.

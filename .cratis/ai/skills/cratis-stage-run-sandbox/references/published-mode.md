# Published mode and package export

## Contents

- When to use it
- Export a package
- Run the package
- Sign-in
- Chronicle and storage
- What a published host serves
- Checks

## When to use it

The sandbox is disposable: random event store, personas, tooling routes. Published mode is the opposite. It runs one immutable, versioned package of a model for real users, with durable storage and real sign-in, and without rendering an application. Choose `cratis render` (`cratis-stage-render-slice`, profile `cratis/stage`) instead when the team wants to own application source code.

A model can be published only when it passes the semantic admission that Stage applies on load, and at least one command or query requires a signed-in caller.

## Export a package

Run the Stage host program's `export` command:

```bash
dotnet Cratis.Stage.Host.dll export --model ./Greenhouse --version <app-version> --name greenhouse --output ./out/greenhouse
```

| Argument | Meaning |
| --- | --- |
| `--model <path>` | A `.play` file or a folder of them. Required. |
| `--version <semver>` | The application version of this package. Required. |
| `--name <publishedName>` | The host label the application is published under. Required. |
| `--output <dir>` | The package folder. Must be absent or empty. Required. |
| `--application-name <name>` | The name recorded in the manifest. Defaults to the model folder name, or the file name without extension. |
| `--publication-id <id>` | The publication the package belongs to. Defaults to a value derived from name, version and model. |
| `--notes` | The package asks for the in-application feedback (Notes) backend. |
| `--runtime-version <semver>` | The Stage runtime the package requires. Defaults to the exporting runtime. |
| `--references <file.json>` | Identifiers the source model gave its elements, as `{ "slice:<Module>.<Feature>.<Slice>": "<id>" }`. Key prefixes are `module`, `feature`, `slice` and `screen`. A key the model does not have is refused. |

Exit `0` is success, `1` means the model was refused, and `2` is a usage error.

The package holds `manifest.json`, `model/` (the verified model files) and a `Dockerfile` that bakes the package into the Stage image at `/stage/package` with published mode switched on. Build the image from the output folder with `docker build`. Export is reproducible: the same model and arguments give the same bytes.

`manifest.json` records the names, version, required runtime, publication id, a digest of `model/`, whether Notes is asked for, the `authentication` requirement derived from the model's policies (`policies`, `roles`, `claims`, and `opaquePolicies` when a policy is a code body), supplied `modelReferences`, and `sinks`: every named sink the model declares with its kind (`readmodels` or `graphs`). Use `authentication` to check that the sign-in provider supplies those roles and claims, and `sinks` to check that the deployment maps every name. Never edit the package: a host refuses one whose model no longer matches the digest.

## Run the package

Select published mode with `Stage:Mode=Published` (environment `Stage__Mode=Published`) or `--published`. The host loads the model from the package at startup. Warm mode is not allowed.

The host refuses to start unless all of these are set. Every configuration refusal exits with code `78` and names each problem on standard error.

| Key | Meaning |
| --- | --- |
| `Stage:Published:PackagePath` | The package folder, or a `.tar.gz` or `.tgz` archive of one. Default `/stage/package`. |
| `Stage:Published:Storage:ConnectionString` or `…ConnectionStringFile` | The database of the bundled Chronicle kernel. Not needed with an external kernel. |
| `Stage:Published:Authentication:Mode` | `TrustedProxy` or `Oidc`. |
| `Stage:Published:TrustedProxies` | Required for `TrustedProxy`: the IP addresses or CIDR networks the sign-in proxy connects from. |
| `AllowedHosts` | The published host names. `*` and empty are refused. |

Optional keys:

| Key | Meaning |
| --- | --- |
| `Stage:Published:Storage:Type` | `MongoDB` (default), `PostgreSql` or `MsSql`. The connection string must be one for that engine. |
| `Stage:Published:EventStore` | The event store name. Default `app-<publishedName>`, stable across restarts and versions. Override it only to keep the data of an application published under another name. |
| `Stage:Published:Chronicle:ClientId` and `…ClientSecret` (or `…ClientSecretFile`) | Credentials the host presents to its kernel. Set both or neither. |
| `CRATIS_CHRONICLE_CONNECTION_STRING_FILE` | Path of a mounted connection string for an external kernel. |
| `Stage:Published:Notes:Enabled` | Host the Notes backend. Defaults to the manifest's value. Then `Notes:ApplicationName` and `Notes:PublicationId` are required. |
| `Notes:Transport` | `SameKernel` (default) or `Http`; with `Http` also `Notes:CollectorUrl` and `Notes:CollectorTokenFile` (or `Notes:CollectorToken`). |
| `Notes:CollectorTenantId` | `Http` only, optional: the tenant the collector knows the publication by. Unset, a note names its own namespace; the collector refuses a note naming another tenant. |
| `Notes:AccessMode` | `Everyone` (default) or `GrantedUsers`, on either transport. Behaves as in a sandbox, including the fail-closed polling over `Http`: see "Limit who may give feedback" in [semantic-runtime.md](semantic-runtime.md). |

The package must also be intact, require this runtime and declare an authentication requirement.

## Sign-in

Sandbox personas are off in both modes.

- **`TrustedProxy`**: a sign-in proxy in front of Stage signs users in and forwards the principal in `x-ms-client-principal`, `x-ms-client-principal-id`, `x-ms-client-principal-name` and `x-ms-client-principal-idp`. These headers are not signed, so:
  - list only the sign-in proxy's own addresses in `Stage:Published:TrustedProxies`, never ingress controllers, load balancers or pod ranges;
  - make the proxy remove every `x-ms-client-principal*` header a client sends before writing its own.

  Stage strips the principal headers from any request that does not come from a trusted address. Forwarded host, protocol and prefix headers are trusted from the same addresses only.
- **`Oidc`**: Stage signs users in with Microsoft Entra ID. Set `Cratis:Authentication:PublicOrigin` (HTTPS; HTTP only on loopback; no path, query or credentials) and `Cratis:Authentication:EntraId:TenantId`, `ClientId` and `ClientCredentials`, from deployment secrets. Navigation is challenged; fetches receive `401`. A request with an `Authorization` header uses bearer authentication and never falls back to the session cookie. Static files and `/stage/status` also need sign-in. Trusted proxies are optional; still restrict direct access to Stage.

## Chronicle and storage

- **Bundled kernel (default)**: runs in the container against the configured database with authentication on and its API and Workbench off. Data survives a restart. Expose only port `9090`; keep the kernel port `35000` inside the pod with no Service or host port.
- **External kernel**: mount its connection string as a file and point `CRATIS_CHRONICLE_CONNECTION_STRING_FILE` at it. No kernel is started and `Stage:Published:Storage:*` is not required. A variable that names a missing, unreadable or empty file exits `78`; there is no fallback to the bundled kernel. Still set `Stage:Published:Storage:Type` to the external kernel's engine when Notes is enabled and the kernel stores in PostgreSQL or SQL Server.
- **Silo state**: the Stage silo (ability-invocation ledger, inbound deliveries, workflow runs, jobs) keeps its grain state in MongoDB, using the published MongoDB connection and database `<eventStore>+silo`, or `Stage:Orleans:ConnectionString` (or `…ConnectionStringFile`) and `Stage:Orleans:DatabaseName` when set. Without any MongoDB (PostgreSql or MsSql storage, or an external kernel without `Stage:Orleans:ConnectionString`) the host starts with in-memory silo state and logs a warning: nothing survives a restart and `once` abilities are refused. Configure MongoDB for the silo; a later major release refuses to start without it. `Stage:Orleans:Storage=InMemory` chooses memory explicitly and silences the warning.
- A connection with `auth=none` is refused. Outside loopback, `Stage:Published:Chronicle:ClientId` and `ClientSecret` must both be set.
- Each application's data is isolated by its event store name on a shared storage server, which is why every published name must be different.

## What a published host serves

The frontend, the model's `/api` operations, `/.cratis/*`, `/stage/status`, `/stage/scene`, `/stage/routes`, `/stage/locales`, `/stage/strings/{locale}` and `/stage/model-references` (application name, published name, version, publication id and the manifest's model references).

Everything else a sandbox offers answers `404`: API documentation, the Workbench proxy, the read-model browser, `/stage/load`, admission, specification runs and package endpoints. Prove behaviour in a sandbox before exporting.

Silo grain storage: with `Stage:Orleans:Storage` unset and no MongoDB target (silo connection or published storage connection), grain state falls back to memory and the host logs a warning. An explicit `Stage:Orleans:Storage=MongoDB` without a connection, or a connection string file that cannot be read, is a configuration refusal (exit `78`); an unreadable secret never becomes memory-only grains. In memory mode, whether by fallback or `Stage:Orleans:Storage=InMemory`, `once` abilities are refused unless `Stage:Invocations:AllowVolatileOnce=true` accepts that a restart can repeat the effect.

## Checks

- Export exits `0` and the manifest's `authentication` and `sinks` match what the deployment provides.
- The host starts without exit `78`.
- An unauthenticated request to a protected operation is refused, and a request with principal headers sent directly to Stage (not through the proxy) is treated as unauthenticated.
- Data is still there after a restart. Silo state (workflow runs, the invocation ledger, deliveries, jobs) lives in MongoDB database `<eventStore>+silo` on the storage connection, or in the database named by `Stage:Orleans:ConnectionString` and `Stage:Orleans:DatabaseName`. Without a MongoDB target it falls back to memory with a warning and is lost on restart, and a later major release will refuse to start. With PostgreSQL, SQL Server or an external kernel, set `Stage:Orleans:ConnectionString`.

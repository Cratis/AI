# Resolve a C# storage connection

Keep static configuration for a fixed destination. Use `Cratis:Arc:ConnectionResolution` for common policy; `ConnectionResolution` under `Cratis:MongoDB`, `Cratis:EntityFrameworkCore` or `Cratis:Neo4j` replaces that policy as a whole. The `Connection` slot chooses placement, then `Identity` supplies credentials. Both default to `Resolver: Default` (keep configuration).

Example resolution block for deterministic placement plus rotating credentials:

```json
{
  "Connection": { "Resolver": "Template", "Template": { "Database": "dispatch-{tenant}" } },
  "Identity": { "Resolver": "Http", "Http": { "Endpoint": "https://platform.example/storage", "Timeout": "00:00:03" } },
  "CacheDuration": "00:01:00"
}
```

- `Template.ConnectionString`, `Database` and `Schema` describe placement, not schema creation. Use only fields the target provider consumes. `{tenant}`, `{purpose}` and `{storage}` expand from the request; a missing value fails.
- `Http.Endpoint` receives a JSON POST, e.g. `{"storage":"MongoDB","purpose":"Runtime","scope":{"tenant":"A"}}`. Return 200 with the requested resolution or 204 only to deliberately keep configuration. Never turn an unknown tenant or directory failure into a default database. `Http.Headers` adds request headers; `Timeout` defaults to 10 seconds.
- `Http.Authentication.Type` defaults to `None`. Choose `ClientCredentials` with `TokenEndpoint`, `Scope`, `ClientId`, `ClientSecret`, or `AzureCredential` with `Scope` and `Credential` (`ManagedIdentity` by default, `WorkloadIdentity` or `Default` when appropriate). `RefreshMargin` defaults to five minutes. These authenticate to the directory, **not** to MongoDB/SQL/Neo4j. Supply sensitive configuration through secret providers.
- `Resolver: Custom` with `CustomType` naming your `IConnectionResolver` is for placement or identity logic not expressible by template or HTTP.
- Answers are cached by storage, purpose and scope; `CacheDuration` defaults to five minutes, bounded by returned `expiresAt`. Recognized credential rejection invalidates the cached resolution. Never log a resolved connection or reuse it across tenants.
- For a schema operation wrap only that operation in `using var purpose = ConnectionPurposeScope.Begin(ConnectionPurpose.Schema);` (`Cratis.Arc.Connections`). Runtime operations otherwise ask for `Runtime`. Test both identities; do not grant schema rights to runtime readers.

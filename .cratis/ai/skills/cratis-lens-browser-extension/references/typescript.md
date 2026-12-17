# Prepare an Arc Node host for Lens

- **Discovery**: run the isolated host with a discovery environment of `Development` (`environmentName` if setting it in code). The `development` option does not select this environment. Keep `introspection.enabled` on; requiring authentication or listing discovery roles blocks Lens's anonymous catalog requests. Keep tenant selection optional on the local host so an anonymous catalog request without a tenant can succeed.
- **Identity**: on the isolated fixture host, register `microsoftIdentityPlatform()` in the builder's `authentication` list. It consumes the three unsigned headers, not a token. Do not register it for a directly reachable deployment. Use the application's usual sign-in or verified ingress there.
- **Tenant selection**: use `TenantResolverType.Header` in `tenancy.sources` to resolve `x-cratis-tenant-id`. Keep membership checks separate from selecting a header or providing a roster.
- **Fixtures**: set `development: true` and supply `developmentUsers` and `developmentTenants` providers only on the local fixture host. Return users with `microsoftIdentity` and tenants with `id` and `name`. The flag enables providers, not identity trust.

**Not supported in this SDK:** Lens's availability view. It loads `/.cratis/structure` together with the availability model, and this SDK does not serve structure; the SDK's own availability gates still apply. The stock `payloadSchema` does not drive Lens's command editor; send required inputs through the application client.

For an Arc React frontend, the stock observable-query snapshot cannot be captured by Lens; use `cratis-arc-diagnose-live-query`.

# Choose an alternate tenant source

## Choose how the tenant is selected

| Configure | Behavior |
| --- | --- |
| nothing | Reads the `x-cratis-tenant-id` header unchanged; missing means `tenantId` is `undefined` |
| `tenancy: { resolve(request, principal) }` | Your resolver alone decides (may be `async`); `undefined` means no tenant; no fallback; Arc does not apply `sources`, `required`, `membershipClaim` or lowercasing to it |
| `tenancy: { sources: [...] }` | Ordered built-in sources, first nonempty answer wins |
| `tenancy: { resolverType }` | One built-in strategy (defaults to `header` once `tenancy` is present); `subdomain` falls back to the header. Never combine with `sources` |

Built-in sources (`TenantResolverType`):

| Source | Option (default) | Reads |
| --- | --- | --- |
| `header` | `httpHeader` (`x-cratis-tenant-id`) | request header |
| `query` | `queryParameter` (`tenantId`) | query string |
| `claim` | `claimType` (`tenant_id`) | own string claim of an authenticated principal |
| `fixed` | `fixedTenantId` (`development`) | configured deployment value |
| `development` | `fixedTenantId` (`development`) | same fixed source; does **not** check the environment |
| `subdomain` | `baseDomain` (required) | the adapter's verified `native.authority`, never raw `Host`/`X-Forwarded-Host` |

Shared options: `required` (unresolved tenant answers 400) and
`membershipClaim` (a comma-separated own claim of an authenticated principal
must include the selected tenant, else 403). Tenant IDs are lowercased and must
be DNS labels (letters, digits, hyphens, at most 63 characters); an invalid
selected ID answers 400. A single-tenant app uses
`{ resolverType: TenantResolverType.Fixed, fixedTenantId: 'default' }`.

Choose ordered `sources` when more than one verified selection workflow is
required. For example, use `[TenantResolverType.Claim, TenantResolverType.Header]`
with `membershipClaim` when the header is a supported fallback. A malformed
selected ID is rejected; selection does not continue to a later source.

`resolverType`, `httpHeader`, `baseDomain`, `queryParameter`, `claimType`, `fixedTenantId`,
`required` and `membershipClaim` also bind from `Cratis:Arc:Tenancy` in
`appsettings.json`; `sources` and `resolve` are code-only.

## Prove membership

- A header, query string or subdomain value is a request, not proof. When
  tenants separate customers, verify membership independently. For a custom
  `tenancy.resolve`, derive or validate the selection against verified caller
  membership there; return lowercase IDs.
- Enforce membership in tenancy options or authorization, never in validators:
  a trusted direct caller can lower the blocking severity.
- Never use `development` or `fixed` to accept a browser-supplied tenant.
- Treat tenant IDs as internal metadata; keep them out of public URLs and
  error text when a customer name would reveal who else uses the system.

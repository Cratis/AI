# Tenant resolution

## Contents

- How resolution works
- Choose a strategy
- Tenant registry
- Verify that the tenant exists
- When no tenant resolves
- Let a person choose among several tenants
- Anti-patterns

## How resolution works

`Cratis:AuthProxy:TenantResolutions` is an ordered list. The strategies run in order until one resolves a tenant.

```json
{
  "Cratis": {
    "AuthProxy": {
      "TenantResolutions": [
        { "Strategy": "Specified", "Options": { "TenantId": "acme" } }
      ]
    }
  }
}
```

- The proxy removes any `x-cratis-tenant-id` the caller sent and writes the tenant it resolved itself. A caller cannot choose the tenant through a header.
- Arc reads `x-cratis-tenant-id` by default, so an Arc backend behind the proxy needs no tenant selector configuration. See `cratis-arc-isolate-tenant` for what the backend does with the tenant.
- The proxy also writes the same value to `Tenant-ID`. That copy is deprecated; read `x-cratis-tenant-id`.
- A tenant id may contain ASCII letters, ASCII digits and `-`, `.`, `_`, `~`, at most 256 characters. `.` and `..` on their own are not tenant ids. A value outside that rule does not resolve.
- In Cratis products the tenant is what people see as a workspace.

## Choose a strategy

| Situation | Strategy | Options and notes |
|---|---|---|
| One tenant per deployment | `Specified` | `TenantId`. The default for a single-tenant application. |
| A fixed list of customer domains | `Host` | Matches the request host against the tenant registry. |
| A subdomain per tenant, provisioned dynamically | `SubHost` | `ParentHost`. `acme.example.com` resolves to `acme`. No registry lookup, so add verification. |
| The identity provider knows the tenant | `Claim` | `ClaimType`. Matches the claim value against `SourceIdentifiers` in the registry. |
| The tenant is in the path | `Route` | `Pattern`, a regular expression with a named group `sourceIdentifier`, for example `^/tenant/(?<sourceIdentifier>[^/]+)`. Matches against `SourceIdentifiers`. |
| A person belongs to several tenants and picks one | `Selection` | `TenantsEndpoint`. See [below](#let-a-person-choose-among-several-tenants). |
| A fallback when nothing else resolves | `Default` | `TenantId`. Put it last. |

- `Claim` without `ClaimType` reads `http://schemas.microsoft.com/identity/claims/tenantid`, the Microsoft Entra tenant id. Set `ClaimType` for any other provider. The claim is read from the identity the proxy itself authenticated, never from a header the caller sent.
- `SubHost` resolves only a single label directly under `ParentHost`: `foo.bar.example.com` and `example.com` itself do not resolve.
- `SubHost` cannot be combined with `Session:CookieDomain`. The proxy refuses to start, because a session cookie shared across the domain would reach every tenant's host.

## Tenant registry

`Host`, `Claim` and `Route` map what they read to a tenant id through `Cratis:AuthProxy:Tenants`, keyed by tenant id:

```json
{
  "Cratis": {
    "AuthProxy": {
      "Tenants": {
        "acme": {
          "Domains": ["acme.example.com"],
          "SourceIdentifiers": ["acme", "tenant-acme"]
        }
      }
    }
  }
}
```

`Specified`, `Default` and `SubHost` do not use the registry.

## Verify that the tenant exists

`SubHost` accepts any single-label subdomain as a tenant id. Have the proxy ask the application whether the tenant exists before it forwards anything:

```json
{
  "Cratis": {
    "AuthProxy": {
      "TenantVerification": {
        "UrlTemplate": "https://platform.example.com/api/tenants/{tenantId}"
      }
    }
  }
}
```

- Any `2xx` status means the tenant exists and the request proceeds. Any other status or a network error serves the tenant-not-found page.
- `SubHost` can set its own `VerificationUrlTemplate` option, which replaces the global template for that strategy.
- Verification answers "does this tenant exist". It does not answer "may this person enter it". That decision is the application's: its identity details answer (`/.cratis/me`) is resolved per person and tenant, and with the default `Required` verification a refusal keeps the person out.

## When no tenant resolves

The table applies to a request that needs a tenant. The proxy's sign-in pages, invitation and registration paths and a service's `AnonymousPaths` proceed without one, and a deployment that redirects unresolved callers to an invitation lobby sends them there instead.

| Configuration | Signed-in person | Anonymous caller |
|---|---|---|
| `TenantResolutions` has entries, none resolves | The no-organization page with `403` | `401` |
| `TenantResolutions` is empty | The request proceeds without a tenant | The request proceeds without a tenant |

An empty `TenantResolutions` is only possible when no service uses `Required` identity verification. `Required` is the default, and the proxy refuses to start with a `Required` service and no tenant resolution. A single-tenant application satisfies this with `Specified`.

## Let a person choose among several tenants

Use `Selection` when one account can belong to several tenants:

```json
{ "Strategy": "Selection", "Options": { "TenantsEndpoint": "https://platform.example.com/api/tenants/selectable" } }
```

`TenantsEndpoint` is an absolute URL the application serves. It returns the tenants of the signed-in person as a JSON array of `{ "id": "...", "name": "..." }`.

| The endpoint answers | Result |
|---|---|
| Exactly one tenant | The tenant is selected automatically. No page is shown. |
| Several tenants | A browser navigation gets the tenant-selection page. Any other caller gets `403`. |
| An empty list, `401` or `403` | The person has no tenant: see [When no tenant resolves](#when-no-tenant-resolves). |
| Unreachable, a timeout, another error or unparseable JSON | `503`. The person is not reported as having no tenant. |

The selection page links to `/.cratis/select-tenant?tenantId=<id>&returnUrl=<path>`. The proxy validates the chosen tenant against the endpoint before it stores the selection.

**In-app tenant switcher.** For a person with more than one tenant the proxy keeps a `.cratis-tenants` cookie: a URL-encoded JSON array of `{ id, name }` that script on the page can read.

1. Show the switcher only when the cookie lists more than one tenant. A person with one tenant never gets the cookie.
2. Switch by navigating the browser to `/.cratis/select-tenant?tenantId=<id>&returnUrl=<current path>`.

Every switch is validated against `TenantsEndpoint` again, so a stale cookie cannot grant a tenant the person has left. The selected tenant is also re-confirmed when `Session:TenantRevalidationInterval` (default 10 minutes) has lapsed.

## Anti-patterns

- Sending `x-cratis-tenant-id` from the frontend to switch tenant. The proxy removes it. Navigate to `/.cratis/select-tenant`.
- `SubHost` without tenant verification. Any subdomain then becomes a tenant id.
- Treating tenant verification as a membership check.
- Putting `Default` or `Specified` before another strategy. They always resolve, so nothing after them runs.
- Configuring tenant selection in the backend as well. Keep Arc's default header selector and choose the strategy in the proxy only.

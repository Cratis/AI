# Behind Cratis AuthProxy: who authenticates what

Read this when the application is deployed behind Cratis AuthProxy. It is deployment configuration under `Cratis:AuthProxy:Services:<service>` and applies to every backend language. Names below are illustrative.

## The boundary

- AuthProxy decides who the caller is before the request reaches the application. The application trusts the principal and tenant AuthProxy forwards and authorizes that identity; it does not check passwords, session cookies or issuer tokens itself. The one exception is a personal access token, which AuthProxy passes on unverified (see Bearer routes).
- The boundary holds only when nothing reaches the application around AuthProxy. Restrict the application's listener to the proxy at the network level. AuthProxy removes caller-supplied identity and tenant headers and writes its own; a route that bypasses it does neither.
- Forwarded identity is not authorization. The application still declares sign-in, roles and policies on each operation and still checks tenant membership.
- Identity verification is `Required` by default for a service with a `Backend`: after sign-in AuthProxy asks the application's `/.cratis/me` and admits a browser caller only on an explicit positive verdict. A refusal, an error, a timeout or an answer without a verdict denies. The application must therefore answer that endpoint with whether this person may use it.

## Choose how a path is admitted

| Caller | Declare on the service | What the application receives |
| --- | --- | --- |
| A person in a browser | Nothing; this is the default | The signed-in principal and tenant. |
| A program with an access token from an authorization server (CLI, MCP client, another service) | A `BearerRoutes` entry with `Issuers` | The principal built from the validated token, without the token's role claims, and the tenant from the token's tenant claim. |
| A program with a personal access token | A `BearerRoutes` entry with `PersonalAccessTokens` | The unverified token in `Authorization`; no principal and no tenant. |
| Anyone, without an account (health, public content, public metadata, a signed link, a signed webhook) | An `AnonymousPaths` entry | No identity at all. |

```json
{
  "Cratis": {
    "AuthProxy": {
      "Services": {
        "dispatch": {
          "Backend": { "BaseUrl": "http://dispatch:8080/" },
          "AnonymousPaths": [ "/api/webhooks/carrier" ],
          "BearerRoutes": [
            {
              "PathPrefix": "/mcp",
              "Issuers": [ { "Issuer": "https://identity.example.test/" } ],
              "Audiences": [ "dispatch-api" ],
              "RequiredScopes": [ "dispatch:read" ],
              "AcceptWithoutIdentityVerification": true
            }
          ]
        }
      }
    }
  }
}
```

The `dispatch` service has a backend, so it takes part in identity verification and the bearer route must set `AcceptWithoutIdentityVerification: true`; without it AuthProxy refuses to start. Setting it is a promise that the application checks tenant membership itself on every request under `/mcp`.

## Bearer routes

A bearer route admits two kinds of credential and treats them differently. It does not validate API keys or any other secret.

### Issuer tokens

- `PathPrefix` is a full external path, matched case-insensitively on segment boundaries; the longest matching prefix wins.
- `Issuers` names the accepted authorization servers. `Audiences` must match the token's `aud` exactly. `RequiredScopes` must all be present.
- The tenant is read from the token claim named by `TenantClaimType` (default `tid`). A token without exactly one tenant is refused with 403; there is no fallback tenant. With `Host`, `SubHost` or `Route` tenant resolution, a token naming another tenant than the addressed one is refused with 403.
- Set `Introspection` on an issuer when a revoked token must stop working quickly; without it a token is accepted until it expires.
- The forwarded principal carries the token's claims except role claims, which are always dropped: roles come from the application, never from the token. Authorize a token caller by scope, policy or the application's own membership data.
- The `Authorization` header is not forwarded to the backend unless the route sets `ForwardAuthorizationHeader`. The backend authorizes the forwarded principal.

### Personal access tokens

- `PersonalAccessTokens: { "ResourceKey": "<key>" }` makes the route accept tokens that start with `<key>_pat_`. AuthProxy checks only the token's shape, checksum and resource key. It does not authenticate the token, and none of the issuer, audience, scope and tenant checks above run.
- The request is forwarded with the `Authorization` header intact, whatever `ForwardAuthorizationHeader` says, and with no principal and no tenant header.
- The application is the only check. It must authenticate the token and then authorize the tenant and the resource on every request, and refuse a request under this route that carries no valid token.
- A route may declare both `Issuers` and `PersonalAccessTokens`. Each credential is handled as one kind and never retried as the other.

### Both kinds

- A bearer route never asks `/.cratis/me`. While any service requires identity verification (the default), AuthProxy refuses to start unless every bearer route sets `AcceptWithoutIdentityVerification: true`. The setting does not relax anything for browser callers.
- A bearer route that overlaps an anonymous path, or that names no credential source (issuer tokens need at least one issuer and one audience), stops AuthProxy at startup.

## Anonymous paths

- An entry is a path prefix and opens everything below it, including routes added later. Name the narrowest path, and keep the reason beside the entry.
- AuthProxy forwards no identity on an anonymous path: principal, tenant and `Authorization` headers are removed, also for a signed-in caller. An operation that needs the caller must not sit under an anonymous path.
- Never list a path that accepts a bearer token, API key or other caller credential (such as `/mcp` or an API prefix). For issuer tokens or personal access tokens declare a bearer route. AuthProxy has no API-key check: an endpoint keyed that way authenticates the key itself, behind `PassCallerAuthorizationPaths` when the key travels in `Authorization`.
- `PassCallerAuthorizationPaths` forwards the caller's `Authorization` header unchanged on a path that is also listed in `AnonymousPaths`; an entry missing from `AnonymousPaths` stops AuthProxy at startup. AuthProxy does not validate that header, so the application becomes the only check. Reserve it for a request that proves itself with its own scheme; prefer a bearer route for tokens.
- An entry that is not a rooted path of literal segments is discarded with a startup warning, and the path stays authenticated.

## Sign-in providers

Declare the identity providers in one place only. For a Screenplay deployment, list them as `Kind` and `Identity` pairs under `Cratis:AuthProxy:Application:Providers` and supply their values per environment (`cratis-environments-and-secrets` skill). Only a standalone AuthProxy without that list configures them directly under `Cratis:AuthProxy:Authentication` (`OidcProviders`, `OAuthProviders`). With both present AuthProxy exits with code 78 before it listens, reporting that `Cratis:AuthProxy:Application:Providers` cannot be combined with providers configured under `Cratis:AuthProxy:Authentication`. Remove one of the two; do not split the providers between them.

## Sessions across tenant hosts

`Session:CookieDomain` shares one sign-in across hosts under a parent domain. It cannot be combined with `SubHost` tenant resolution: AuthProxy refuses to start, because one session would then be valid on every tenant's host. With a tenant per sub-host, leave `CookieDomain` empty so each tenant host keeps its own session.

## Verify

1. Without a credential, a bearer-route path answers 401 and an ordinary path does not reach the application.
2. An issuer token for another tenant, or one missing a required scope, is refused before the application.
3. Forged `x-cratis-tenant-id` and `x-ms-client-principal*` values never survive. On an authenticated request the application sees AuthProxy's values, not the forged ones. On an anonymous path, and on a personal-access-token request, it sees none of these headers.
4. A browser caller for whom `/.cratis/me` answers "not authorized", or does not answer, is not admitted.
5. On a route that accepts personal access tokens, the application refuses a well-formed but unknown or revoked token, and a valid token used for another tenant.
6. A request that skips the proxy cannot reach the application's listener.
7. No path that serves a credential-bearing endpoint appears in `AnonymousPaths`, and none appears in `PassCallerAuthorizationPaths` unless the application authenticates that credential itself.

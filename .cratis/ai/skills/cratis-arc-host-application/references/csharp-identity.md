# Authentication and identity in a C# Arc host

## Contents

- The model
- ASP.NET Core host
- Self-hosted listener
- Forwarded identity
- Claims on a forwarded principal
- Identity details
- Development users and tenants
- Read the caller in code
- Avoid

## The model

Three separate things, in this order:

1. **Authentication** establishes a `ClaimsPrincipal` for the request. The host owns this; Arc does not infer a scheme.
2. **Identity details** enrich what the frontend shows for that principal, served at `/.cratis/me`.
3. **Authorization** decides per command or query; the `cratis-arc-authorize-request` skill teaches it.

## ASP.NET Core host

Use ASP.NET Core authentication schemes (JWT bearer, cookies, OpenID Connect, or the forwarded-header scheme below) and put the middleware before Arc:

```csharp
var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.UseCratisArc();
app.Run();
```

Behind Azure App Service or Container Apps authentication, or Cratis AuthProxy, register the scheme that rebuilds the principal from the `x-ms-client-principal`, `x-ms-client-principal-id` and `x-ms-client-principal-name` headers:

```csharp
using Cratis.Arc.Identity;

builder.AddCratisArc(options => options.TrustForwardedIdentityHeaders = true);
builder.Services.AddMicrosoftIdentityPlatformIdentityAuthentication();
builder.Services.AddAuthorization();
```

The scheme is named `MicrosoftIdentityPlatform`; pass a string to use another name. `AddCratis()` registers this scheme for you, but it stays inert until the trust option is on.

## Self-hosted listener

`ArcApplication` hosts discover `IAuthenticationHandler` implementations and try them in turn. Do not rely on their order; make each handler's applicability unambiguous.

| Result | Meaning |
| --- | --- |
| `AuthenticationResult.Anonymous` | This handler does not apply; the next one is tried. |
| `AuthenticationResult.Succeeded(principal)` | Stops the sequence and sets the request principal. |
| `AuthenticationResult.Failed(reason)` | Stops the sequence without authenticating. |

```csharp
using Cratis.Arc.Authentication;
using Cratis.Arc.Http;

public class BearerTokenAuthenticationHandler(ITokenValidator validator) : IAuthenticationHandler
{
    public async Task<AuthenticationResult> HandleAuthentication(IHttpRequestContext context)
    {
        if (!context.Headers.TryGetValue("Authorization", out var header) ||
            !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticationResult.Anonymous;
        }

        var principal = await validator.Validate(header["Bearer ".Length..].Trim());
        return principal?.Identity?.IsAuthenticated == true
            ? AuthenticationResult.Succeeded(principal)
            : AuthenticationResult.Failed("Invalid credentials");
    }
}
```

`ITokenValidator` is application-owned: it must verify signature, issuer, audience and lifetime. Decoding a token is not validating it.

- With handlers present, a protected endpoint returns 401 when none succeeds and 403 when the caller lacks a required role.
- Handlers also run on anonymous endpoints, so a signed-in caller is still known there. Override `AppliesToAnonymousEndpoints` to return `false` to skip a handler on those endpoints, or check `context.AllowsAnonymous()` inside the handler.
- With no handlers, an endpoint that requires authentication throws `AuthenticationRequiredWithoutHandlers` instead of serving.
- The built-in `MicrosoftIdentityPlatformAuthenticationHandler` reads the same three forwarded headers and returns `Anonymous` until `TrustForwardedIdentityHeaders` is on. A custom handler that reads forwarded headers must check that option itself.

## Forwarded identity

| Mode | Enable | Use when |
| --- | --- | --- |
| Unsigned headers | `TrustForwardedIdentityHeaders` | The ingress authenticates callers, strips caller-supplied identity headers, writes its own, and the backend cannot be reached around it. Base64 is not a signature. |
| Signed forwarding | `TrustForwardedIdentityHeaders` and `ForwardedIdentity:Enabled`, with `Audience` and 1 to 8 `Keys` (`KeyId`, `SecretBase64` of 32 random bytes) | The ingress can sign what it forwards. Unsigned forwards then establish no identity. Provision secrets through a secret provider. Optionally require the forwarding peer's client certificate with `ForwardedIdentity:ClientCertificate`. |
| Acting on behalf of | `OnBehalfOf:Enabled` with `Issuer`, `Audience`, `SigningKeys` | Support staff or an agent acts for a user. The represented user supplies roles; the actor is kept for audit, and with Chronicle is recorded as the cause of the events. |
| Verified callers | `arc.WithVerifiedCallers(...)` | Agents and machine callers on a dedicated port; see `cratis-arc-expose-mcp-operation`. |

Signed envelopes are accepted from 60 seconds in the past to 30 seconds ahead, so keep node and ingress clocks synchronized. Each nonce is accepted once per audience and key. Replay detection is per process (up to 100,000 live entries; a full cache rejects new requests) and is not shared across replicas or restarts, so give each replica its own key or route a caller to one replica when cross-replica replay matters. To rotate, add the new key alongside the old, switch the ingress to it, then remove the old key once its last envelopes have expired (about 90 seconds).

For mutual TLS set `ForwardedIdentity:ClientCertificate:Required`, point `TrustedCertificateAuthoritiesPath` at a mounted PEM bundle and set `AllowedDnsNames` to exact peer DNS SANs. No system roots, wildcard names or CN fallback. `ReloadInterval` defaults to one minute. For delegation, set `OnBehalfOf:Service` if assertions must also match this service.

A rejected forwarded credential leaves the request anonymous; it does not veto an earlier successful native authentication. Signature validity grants no roles, proves no tenant membership and authorizes nothing.

## Claims on a forwarded principal

Arc builds a forwarded principal from the forwarded payload: it copies every payload claim, sets `ClaimTypes.Name` from `userDetails`, sets `ClaimTypes.NameIdentifier` and `sub` from the forwarded identity id (`x-ms-client-principal-id`) after dropping payload copies of those two, and adds one `ClaimTypes.Role` claim per `userRoles` entry.

The provider the ingress signed the caller in with goes to the reserved claim `MicrosoftIdentityPlatformClaims.IdentityProvider` (`Cratis.Arc.Identity`, value `urn:cratis:arc:identity:provider`):

- Arc removes forwarded claims of that type (ignoring case) before adding its own, so there is one value from one source. That is not authenticity: whoever can reach the backend with an unsigned header can choose the value.
- The value is the forwarded `identityProvider` field, copied unchanged and untrimmed. The claim is absent when that field is missing or blank; handle absence explicitly (refuse, or record it as unknown) and never substitute a default provider.
- Read it with `FindFirst` or `FindAll`, which compare claim types the same way the removal does:

```csharp
var provider = principal.FindFirst(MicrosoftIdentityPlatformClaims.IdentityProvider)?.Value;
```

- Never enumerate claims and normalize types, for example with `Trim`. That widens the match to forged types Arc did not remove (such as one with trailing whitespace), and because payload claims come before Arc's claim, `FirstOrDefault` returns the forgery.
- The meaning belongs to the ingress, not to Arc. Cratis AuthProxy forwards its canonical provider key when canonical identity is configured, and then also publishes it as `urn:cratis:identity:provider-key`. Otherwise it forwards the authenticated identity's authentication type, which can be a protocol artifact such as `AuthenticationTypes.Federation` rather than a provider name; for bearer routes this is the route's configured value (`bearer` by default); and `unknown` when it has none. Other ingresses may forward a scheme or display name that changes when the provider is renamed. A present value is therefore not proof of a known provider. Use the claim for audit and diagnostics only. For a durable key, read the claim the ingress publishes for that purpose, or map to an application-owned provider key, and pair it with `NameIdentifier`, never with names or email.

## Identity details

Implement `IProvideIdentityDetails<TDetails>` when the frontend needs more than the principal carries. Arc discovers it; Arc's own default provider does not count.

```csharp
using Cratis.Arc.Identity;

public record StaffDetails(string DisplayName, string? Depot, string Department);

public class StaffDetailsProvider(IStaffDirectory directory) : IProvideIdentityDetails<StaffDetails>
{
    public async Task<IdentityDetails> Provide(IdentityProviderContext context)
    {
        var member = await directory.Find(context.Id);
        var department = context.Claims.FirstOrDefault(claim => claim.Key == "department").Value ?? string.Empty;
        return new IdentityDetails(member is not null, new StaffDetails(context.Name.Value, member?.Depot, department));
    }
}
```

- `IdentityProviderContext` carries `Id` (the `sub` claim, `unknown` when absent), `Name` and `Claims`.
- `Claims` is an `IEnumerable<KeyValuePair<string, string>>`: the key is the claim type and the value the claim value. Read `.Key` and `.Value`; these are not `System.Security.Claims.Claim` objects, so there is no `.Type`. `KeyValuePair` is a struct: `FirstOrDefault(...)` never returns null, so write `.Value`, not `?.Value`, and treat a null `Value` as "claim absent".
- The type argument declares the shape of the details. When discovery exposes `/.cratis/identity-details/schema`, that endpoint describes the shape. Import the generated TypeScript type instead of declaring a frontend copy. The non-generic `IProvideIdentityDetails` has the same `Provide` method but gives the frontend no generated type.
- `IdentityDetails(IsUserAuthorized, Details)`: `false` makes `/.cratis/me` answer 403. That gates application entry in the frontend only; it adds no claims and protects no command or query.
- Arc picks the provider whenever a DI scope first resolves it, not when the host builds. Arc's endpoint mapping does not resolve it. When discovery finds more than one implementation (a referenced project or package can contribute one), the host still starts, but every resolution throws `MultipleIdentityDetailsProvidersFound`, including your own startup code that resolves it from a scope. In requests that means a signed-in `/.cratis/me`, `IIdentityProvider.Get()` for a signed-in caller, and a `/.cratis/identity-details/schema` request that passes discovery access (anonymous callers included only where anonymous discovery is allowed, by default in Development). Anonymous `/.cratis/me` still answers 401 and `Get()` outside a request returns anonymous, so the conflict can go unnoticed until someone signs in or requests the schema. Pin one with `options.IdentityDetailsProvider = typeof(StaffDetailsProvider)` in `AddCratisArc`, or call `builder.Services.AddIdentityProvider<StaffDetailsProvider>()` after `AddCratisArc`; use the latter in a trimmed or NativeAOT host.
- `/.cratis/me` returns 401 without an authenticated principal. Arc's handlers for `/.cratis/me` (including the 401 and 403 it returns), `/.cratis/users` and `/.cratis/tenants` set `Cache-Control: no-store, private` and add `Cookie` to `Vary`; an existing `Vary: *` is kept. When a response is produced before the handler runs, such as a roster request that authorization refuses, the handler does not add these headers. `/.cratis/me` is specific to the caller; the rosters may be the same for every caller but list development users and tenants. A shared cache such as a CDN or gateway must bypass these routes or honour those headers. One that overrides them risks serving one user's identity to another, or a stale 401 to someone who has just signed in.
- Without a custom provider, authenticated callers pass with empty details.

## Development users and tenants

`ICanProvideUsers` and `ICanProvideTenants` feed `/.cratis/users` and `/.cratis/tenants`, which development tooling uses to switch user and tenant. They are rosters only: they authenticate nobody and prove no membership.

```csharp
using Cratis.Arc.Identity;
using Cratis.Arc.Tenancy;

public class DevelopmentUsers : ICanProvideUsers
{
    public Task<IEnumerable<User>> Provide() => Task.FromResult<IEnumerable<User>>(
    [
        new User(
            new ClientPrincipal
            {
                UserId = "dana@example.test",
                UserDetails = "Dana Dispatcher",
                IdentityProvider = "aad",
                UserRoles = ["dispatcher"]
            },
            Details: new { Depot = "North" })
    ]);
}

public class DevelopmentTenants : ICanProvideTenants
{
    public Task<IEnumerable<Tenant>> Provide() => Task.FromResult<IEnumerable<Tenant>>(
    [
        new Tenant("north", "North depot")
    ]);
}
```

Both endpoints are anonymous in Development and need authentication elsewhere; `Introspection:IdentityDiscovery = false` removes them. Keep development providers out of deployed hosts.

## Read the caller in code

Inject `ICurrentPrincipalAccessor` (`Cratis.Arc.Authorization`) and read `Current`, a `ClaimsPrincipal?`. Use it, not identity details, for decisions about the caller.

In an on-behalf session `Current` is the represented user, and `[Authorize]`, `[Roles]` and policies evaluate that user. The actor's roles never grant the represented user access; to restrict by who is acting, check the actor explicitly (see `cratis-arc-authorize-request`). Read the actor with the `Cratis.Arc.Identity` extensions: `principal.GetActor()` returns the acting `ClaimsIdentity`, or null outside such a session; `principal.IsActedOnBehalfOf()` tests for one.

```csharp
if (principals.Current is { } principal && principal.GetActor() is { } actor)
{
    audit.Record(actedBy: actor.Name, onBehalfOf: principal.Identity?.Name);
}
```

`audit` stands for an application service. A request carrying the on-behalf headers (`OnBehalfOfHeaders.ActorHeader`, `OnBehalfOfHeaders.AssertionHeader`) fails authentication unless `OnBehalfOf:Enabled` and `TrustForwardedIdentityHeaders` are both on and the assertion verifies.

Inject `IIdentityProvider` (`Cratis.Arc.Identity`) when backend code needs the same identity result the frontend receives.

- `Get()` and `Get<TDetails>()` build it from the current principal and the details provider. With no request context or no authenticated principal the result is anonymous.
- `Get()` ignores the `.cratis-identity` cookie: a client setting that cookie cannot change the identity or roles. `SetCookieForHttpResponse(result)` writes the result as the response body and only expires a legacy cookie; it neither writes a cookie nor establishes a principal.
- `ModifyDetails<TDetails>(transform)` applies only when the details are a `TDetails`. It then writes the modified result as the current response (write no other body after it) and saves nothing; persist a change through an application operation the details provider reads.
- The result is presentation data: do not authorize from its `IsAuthenticated`, `IsAuthorized`, roles or details. Keep secrets and unnecessary personal data out of details, since they reach the browser.

## Avoid

- Do not enable `TrustForwardedIdentityHeaders` without the ingress boundary; anyone who reaches the backend could then name themselves.
- Do not accept custom headers such as a user id or role header without the same boundary.
- Do not authorize from `IdentityDetails`, the development rosters or a tenant header.
- Do not normalize claim types when reading reserved claims, and do not persist the provider claim as a durable key.
- Do not test only the valid token: cover missing, malformed, expired, wrong-issuer and wrong-audience credentials, and forged forwarded headers.

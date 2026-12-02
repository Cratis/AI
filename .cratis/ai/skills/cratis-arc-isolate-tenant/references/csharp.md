# Isolate an Arc operation by tenant in C#

## Admit a named tenant before using its services

Use an ASP.NET Core host with `Cratis.Arc` and a configured authentication scheme that verifies the identity provider's credentials. Names are illustrative. Here the verified identity carries one `member_of` claim per grant. The caller chooses **among** those grants with `x-cratis-tenant-id`; the header never grants access.

```csharp
using Cratis.Arc.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;

// In the existing host, after configuring authentication:
builder.AddCratisArc(options =>
{
    options.Tenancy.StrictValidatorMembership = true;
    options.Tenancy.RequireDuplicateHeaderPreservation = true;
});
builder.Services.AddScoped<ITenantMembership, DispatchMembership>();
var app = builder.Build();
app.UseAuthentication();
app.UseCratisArc();
await app.RunAsync();

public class DispatchMembership : ITenantMembership
{
    public bool IsMember(ClaimsPrincipal principal, TenantId tenant) =>
        !tenant.IsDefault && !string.IsNullOrWhiteSpace(tenant.Value) &&
        principal.Identities.Any(identity => identity.IsAuthenticated &&
            identity.HasClaim("member_of", tenant.Value));
}
```

Use only identities from trusted authentication schemes. In a combined host configure the existing `AddCratis(configureArcOptions: ...)` registration instead of adding Arc twice. All registered membership checks must return true; a thrown check or failed membership-service resolution also denies access. The `AddScoped<ITenantMembership, …>()` registration is required: convention-based registration does not supply the hook, and with no checks registered, selection alone succeeds and nothing is checked. `IsMember` is synchronous: load external grants during authentication rather than blocking here.

- `StrictValidatorMembership` defaults to false. Enable it to propagate membership denials arising in validation as authorization failures. In custom exception handling, `TenantMembershipDenied.IsCauseOf(exception)` recognizes direct, inner and aggregate denials; never turn one into a successful validation.
- `RequireDuplicateHeaderPreservation` defaults to false. With the header or subdomain resolver, HttpListener warns by default and refuses startup when preservation is required. Use ASP.NET Core; otherwise require a trusted ingress that removes all incoming selector headers, injects exactly one, and prevents direct backend access.
- `options.Tenancy.IngressValidatesTenant = true` suppresses the missing-membership startup warning for header, query and subdomain selection. Default false. Set it only for actual ingress enforcement; it neither authorizes the request nor changes resolver behavior.

## Select one source

`Cratis:Arc:Tenancy` binds `TenancyOptions`; `ResolverType` selects one strategy. Inside the existing Arc options callback choose **one** of the following. Omitting an optional name leaves its configured value in place.

| Selection | Example | Contract and defaults |
|---|---|---|
| Header (default) | `options.UseHeaderTenancy("X-Dispatch-Tenant")` | `HttpHeader` defaults to `x-cratis-tenant-id`. |
| Query | `options.UseQueryTenancy("yard")` | `QueryParameter` defaults to `tenantId`. For header and query, comma-separated values are trimmed, empty entries discarded, and exactly one distinct case-sensitive value must remain; disagreement selects nothing. |
| Claim | `options.UseClaimTenancy("active_yard")` | First matching claim on the request principal; `ClaimType` defaults to `tenant_id`. Authenticate first; keep the active claim distinct from the grant list. |
| Subdomain | `options.UseSubdomainTenancy("dispatch.example", "X-Yard")` | Exactly one normalized DNS label before `BaseDomain`; otherwise fall back to `HttpHeader`. A blank fallback header disables fallback. Use the same canonical host at ingress (including internationalized names). |
| Fixed | `options.UseFixedTenancy("east")` | Single deployment tenant, independent of caller. `FixedTenantId` defaults to `development`. |
| Development | `options.UseDevelopmentTenancy("sandbox")` | Same fixed ID setting; `DevelopmentTenantId` is an obsolete alias. Not restricted to Development environments. |

`TenancyOptionsValidator` checks `BaseDomain` for Subdomain selection (the fluent helper also checks immediately). Provide the deployment's domain, not an empty value or bare top-level label. The validator does not check every selector name: validate your configuration for nonblank names and a usable fixed ID as applicable.

For a trusted application-specific source, implement `ITenantIdResolver` (`public string Resolve()`), returning an empty string for absence. For example, in a deployment using a validated installation record: `public string Resolve() => installation.TenantCode;`. Register the implementation **after** Arc, e.g. `builder.Services.AddSingleton<ITenantIdResolver, InstallationTenantResolver>();`. Do not capture request-scoped services in the singleton or cache a request's tenant on it. Keep the membership check.

## Consume the context and prove the partition

In an admitted operation inject `ITenantIdAccessor` and read `TenantId tenant = tenantIds.Current;`. `TenantId` wraps a string. An empty resolver result maps to `TenantId.NotSet` (`[NotSet]`); `IsDefault` covers both that and `TenantId.Default` (`Default`). Neither is a named tenant. Never fall back to a shared database on a tenant-only route.

For a trusted worker **authorize the job and its named tenant first**. `Begin` sets ambient state, not permission; request membership is not a job authorization mechanism. With `ITenantScope tenants` and `IServiceScopeFactory services` injected:

```csharp
using var tenantScope = tenants.Begin(job.TenantId);
await using var servicesForJob = services.CreateAsyncScope();
var dispatch = servicesForJob.ServiceProvider.GetRequiredService<DispatchWriter>();
await dispatch.Apply(job);
```

The explicit scope flows across awaits; disposal restores the surrounding tenant. Finish all tenant work before disposal. Do not reuse tenant-bound services across jobs. Create the DI scope inside the tenant scope, as above, so tenant-scoped services resolve for that tenant; `ITenantIdAccessor.Current` inside it returns the selected tenant.

Explicit scopes need Arc's `TenantIdAccessor` as the effective `ITenantIdAccessor`. With a custom accessor registered, before or after Arc, resolving `ITenantScope` throws `ExplicitTenantScopeRequiresArcAccessor` instead of selecting a tenant the accessor would ignore.

Arc's `WithChronicle()` integration selects `TenantNamespaceResolver` unless overridden: named IDs map to their own namespace, default IDs to Chronicle's default namespace, and IDs containing a comma are rejected. Check read-model routing separately using `cratis-arc-connect-storage`. Write dispatch ticket 42 with a different destination in two tenants and query each as its member; neither read may see the other destination. A missing, conflicting, default or unauthorized selector must deny both command and query without touching business storage. If either test fails, check admission and both storage targets before deploying. Membership does not replace resource authorization within one tenant.

## Supply a development chooser

Implement the provider in a discovered application assembly. When exposed, `/.cratis/tenants` concatenates discovered providers' results. This is a directory, not an access-control list.

```csharp
public class DispatchTenants : ICanProvideTenants
{
    public Task<IEnumerable<Tenant>> Provide() =>
        Task.FromResult<IEnumerable<Tenant>>([new Tenant("east", "East yard")]);
}
```

## Not supported in this SDK

- **Configurable ordered source chain:** choose one resolver, or implement explicit precedence and conflict handling in `ITenantIdResolver`.
- **Required-selection switch:** reject default and blank IDs in the admission check, as above.
- **Membership-claim option:** implement `ITenantMembership` against verified grants; claim-based selection alone is not a membership policy.

# Resolve and verify tenant scope in Java

Use the Arc servlet host (`io.cratis:arc-spring-boot-starter`) and configure authenticated principals before admitting tenant work. Tenant types are in `io.cratis.arc.tenancy`; bean examples belong in Spring configuration.

This reference is the Java isolation checklist. When installed, `cratis-arc-identity-and-tenancy-kotlin` owns authentication, identity and tenant-resolution setup for every JVM language, and `cratis-arc-spring-data-kotlin` owns tenant-routed Spring Data stores.

## Admit a request

On a tenant-only Spring host set `cratis.arc.tenancy.required=true`. Keep the default header resolver when callers switch among their memberships per request; when the identity provider assigns the active tenant, select `CLAIM` with a distinct `claim-type` instead (see Select a tenant). Missing selection otherwise bypasses the evaluator. The default evaluator permits anonymous callers and empty membership sets. Replace it with an `io.cratis.arc.springboot.TenantAccessEvaluator` bean in a Spring configuration class. Here the identity provider issues one `tenant_id` claim per granted tenant; the header only selects one.

```java
@Bean
TenantAccessEvaluator tenantAccess() {
    return (tenant, context) -> {
        var caller = context.getPrincipal();
        return !tenant.value().isBlank() && !tenant.isDefault() && caller != null && caller.isAuthenticated()
            && caller.getClaims().stream().anyMatch(c ->
                "tenant_id".equals(c.getType()) && tenant.value().equals(c.getValue()));
    };
}
```

Through both command and query routes, omit the header as a member (400). With a named tenant selected, try an anonymous caller, an authenticated caller without grants and one granted only a different tenant. Each must be denied before any handler or storage access; a matching grant must reach only its namespace.

## Select a tenant

Set these Spring properties under `cratis.arc.tenancy.`. Choose one source unless clients genuinely need an ordered fallback:

| `resolvers` | Selection and configuration |
|---|---|
| `HEADER` (default) | `header-name=X-Dispatch-Tenant` changes the case-insensitive header lookup. If omitted, `cratis.arc.tenant-header` supplies the name (normally `x-cratis-tenant-id`). |
| `QUERY` | `query-parameter-name=workspace` changes the parameter from `tenantId`; Spring takes its first value. |
| `CLAIM` | `claim-type=dispatch_tenant` changes the type from `tenant_id`; selects the first nonblank matching value. Use an active-tenant claim, not an unordered list of memberships. |
| `SUBDOMAIN` | Set `base-domain=dispatch.example`; `north.dispatch.example` selects `north`. Only one DNS label qualifies. Host comparison normalizes case, port and internationalized names. A nonmatch tries the effective header within this resolver. |
| `FIXED` | Set `fixed-tenant-id=north` for one deployment-wide ID. |
| `DEVELOPMENT` | Local-only fixed selection, also using `fixed-tenant-id`. Both fixed strategies default to `development`, not `Default`. |

For example, `cratis.arc.tenancy.resolvers=CLAIM,HEADER` takes the first nonblank answer; a denial is not an invitation to try another source. The built-in configuration rejects empty, null or duplicate entries, blank active selector settings and a subdomain base that isn't a valid multi-label domain or is an address literal. `required` defaults to false and checks absence, not sentinel values. `constrain-to-authenticated-claims` defaults to true: the built-in evaluator compares nonempty grants of `claim-type` for authenticated callers, except for fixed/development selections. Setting it false disables even that constraint. Keep the explicit evaluator above for positive admission.

For custom selection register a `TenantIdResolver` bean instead of relying on `resolvers`. Return null for no answer. For example, to reuse header selection after a trusted principal claim:

```java
@Bean
TenantIdResolver dispatchTenant() {
    TenantIdResolver active = ctx -> {
        var value = ctx.claim("dispatch_active");
        return value == null ? null : TenantId.of(value);
    };
    return new CompositeTenantIdResolver(List.of(active, new HeaderTenantIdResolver()));
}
```

`TenantResolutionContext` supplies `header(name)`, `queryParameter(name)`, `claim(type)`, `getHost()` and `getPrincipal()`. To compose built-ins directly, use `HeaderTenantIdResolver`, `QueryStringTenantIdResolver` (also `QueryTenantIdResolver`), `ClaimTenantIdResolver`, `SubdomainTenantIdResolver`, `FixedTenantIdResolver` or `DevelopmentTenantIdResolver`; pass `TenancyOptions(headerName, queryParameterName, claimType, baseDomain, fixedTenantId)` to customize them.

## Scope a job and route storage

`TenantId.of(text)` wraps the ID; `value()` unwraps it. `isDefault()` recognizes `TenantId.NOT_SET` and `TenantId.DEFAULT`, not `TenantId.DEVELOPMENT`. Reject blank values separately. For an already authorized named job tenant, resolve and use the store inside the scope:

```java
TenantContextBridge.withTenant(approvedId, () -> {
    var id = TenantContextBridge.currentTenant();
    var store = Objects.requireNonNull(eventStores.resolve(id.value()));
    processDispatches(store);
});
```

`withTenant` accepts `Runnable` or a result-producing `Callable<T>`. `currentTenant()` sees the nearest bridge scope on the calling thread, otherwise null. Do not assume executor tasks inherit it; establish their authorized scope where they execute. `TenantEventStoreResolver.resolve(null)` in the standard Chronicle wiring selects the default store; a named namespace uses `TenantEventStoreProvider.provide(namespace)` or the default store only if its namespace matches. Never convert an unresolved named store into a shared-store fallback.

For Spring Data Mongo, supply a `TenantAwareMongoOperationsResolver`, e.g. `id -> new TenantMongoOperations(id, Objects.requireNonNull(isolatedOperations.get(id)))`, where each registered operations object targets that tenant's database. The adapter checks the returned binding ID; relabeling a shared operations object does not isolate data. For connection wiring use `cratis-arc-connect-storage`. Test the same dispatch ID in two tenants on both reads and writes, and check scope cleanup after a failing job.

## Publish a development directory

```java
@Bean
AsyncTenantsProvider dispatchTenants() {
    return () -> CompletableFuture.completedFuture(List.of(
        new Tenant(TenantId.of("north"), TenantName.of("Northern Dispatch"))));
}
```

Spring adapts these beans alongside coroutine `TenantsProvider` beans. For explicit composition use `new TenantsProviderAggregator(List.of(new AsyncTenantsProviderAdapter(dispatchTenants())))`; `provideAsync(scope)` uses a caller-owned coroutine scope, `provideBlocking()` suits test setup. Aggregation keeps the first entry per ID in provider order. These choices are display data, never membership evidence.

## Not supported in this SDK

- No ingress-verification declaration or duplicate-header preservation requirement. Reject ambiguous tenant headers at trusted ingress before servlet capture (which takes one value); still evaluate membership.
- No strict validator-membership switch. Deny access in `TenantAccessEvaluator` before command or query execution, not as suppressible business validation.

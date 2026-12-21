# Java: identity and tenancy in Arc

## Contents

- Packages and registration
- Authentication handlers
- Authorization declarations and policies
- Identity details
- Tenant resolution and access
- Ambient tenant scope
- Development users and tenants
- Trusted platform identity
- Testing
- Not supported in this SDK

## Packages and registration

Everything here is registered as a Spring bean in an Arc Spring Boot application; Arc discovers the beans by type. Java code uses the `CompletionStage` or blocking variants and never implements a suspending method. Names in the examples are illustrative.

| Package | Types |
| --- | --- |
| `io.cratis.arc.authentication` | `AsyncAuthenticationHandler`, `AuthenticationRequestContext`, `AuthenticationResult`, `AuthenticationFailureReason` |
| `io.cratis.arc.authorization` | `ArcPrincipal`, `Authorize`, `Roles`, `AllowAnonymous`, `AuthorizationPolicy`, `AuthorizationResult` |
| `io.cratis.arc.java` | `BlockingAuthorizationPolicyAdapter`, `AsyncAuthorizationPolicyAdapter` |
| `io.cratis.arc.identity` | `AsyncIdentityDetailsProvider`, `IdentityProviderContext`, `IdentityDetails`, `IdentityClaim`, `User`, `AsyncUsersProvider`, `AsyncUsersProviderAdapter`, `UsersProviderAggregator` |
| `io.cratis.arc.tenancy` | `TenantId`, `TenantName`, `Tenant`, `TenantIdResolver`, `TenantResolutionContext`, `TenancyOptions`, the standard resolvers, `TenantContextBridge`, `AsyncTenantsProvider`, `AsyncTenantsProviderAdapter`, `TenantsProviderAggregator` |
| `io.cratis.arc.springboot` | `TenantAccessEvaluator`, `ArcPlatformIdentityTrust`, `ArcPlatformAuthenticationFilter` |
| `io.cratis.arc.commands`, `io.cratis.arc.queries` | `CommandContext`, `QueryContext` |

## Authentication handlers

Register a handler only when Spring Security does not already authenticate the credential. Handlers run in Spring `@Order`, in one chain with any Kotlin handlers; the first success or failure ends the chain. Complete the stage without blocking the request thread.

```java
@Bean
@Order(10)
AsyncAuthenticationHandler deviceKeyAuthentication(DeviceKeys devices) {
    return context -> {
        String key = context.header("X-Device-Key");
        if (key == null) {
            return CompletableFuture.completedFuture(AuthenticationResult.ANONYMOUS);
        }
        return devices.verify(key).thenApply(device -> device == null
            ? AuthenticationResult.failed(AuthenticationFailureReason.of("unknown-device-key"))
            : AuthenticationResult.succeeded(new ArcPrincipal(
                device.label(),
                true,
                Set.of("device"),
                device.id(),
                List.of(new IdentityClaim("tenant_id", device.tenant())),
                "DeviceKey")));
    };
}
```

Once any handler exists, protected operations accept only the principal the chain returns; a caller Spring Security (or the platform bridge) already authenticated gets 401 if every handler declines. When those callers must keep working, accept the host principal in a last handler, after the custom one, so a presented but rejected custom credential still fails:

```java
@Bean
@Order(100)
AsyncAuthenticationHandler hostAuthentication() {
    return context -> CompletableFuture.completedFuture(context.getPrincipal().isAuthenticated()
        ? AuthenticationResult.succeeded(context.getPrincipal())
        : AuthenticationResult.ANONYMOUS);
}
```

- On an operation declared anonymous a failed result does not stop the request, and it does not clear the host identity: the operation runs with the principal Spring Security captured, or anonymously when there is none. Test host-only, custom-only and rejected submissions on both protected and anonymous operations.
- `ArcPrincipal` arguments are name, authenticated flag, roles, id, claims and authentication scheme; trailing arguments may be omitted. The id falls back to the name, then to `unknown`. `isInRole(role)` tests one role.
- `context.header(name)` returns the first value and `context.headerValues(name)` all values; lookups ignore case. `context.getCookies()` never contains the identity cache cookie.
- `context.getPrincipal()` is the principal the host already captured. `context.getTenant()` is the raw value of the configured tenant header only; it has not been checked for access, so never treat it as membership.
- `AuthenticationResult.failed` also accepts a list of reasons. Reasons stay server-side; the caller gets a generic 401.
- Once any handler is registered, the command and query metadata routes, the development user and tenant routes and the identity-details schema route stay anonymous in Arc's own layer.
- Supplying your own `Authentication` bean replaces the whole ordered chain. Do it only when the application owns every credential decision.

## Authorization declarations and policies

Declare requirements on the command or read-model class, or on the operation (`handle` or the static query method). An operation that declares anything replaces the class default entirely.

```java
@Command
@Authorize(policy = "activeSubscription", schemes = {"DeviceKey", "Bearer"})
@Roles({"operator", "supervisor"})
public record RecalibrateSensor(String sensorId) {
    public void handle() { /* ... */ }
}

@ReadModel
@Authorize
public record StatusBanner(String message) {
    @AllowAnonymous
    public static StatusBanner current() {
        return new StatusBanner("All systems nominal");
    }
}
```

- An operation without any declaration already requires an authenticated caller; mark public operations `@AllowAnonymous`.
- `@Authorize` alone requires an authenticated caller. `policy`, `roles` and `schemes` add checks, and all declared checks must pass; within roles or schemes one match is enough. Schemes compare without regard to case.
- `@Roles` is repeatable on one target and the lists combine.
- `@AllowAnonymous` together with `@Authorize` or `@Roles` on the same class or the same operation stops code generation, as does declaring `@AllowAnonymous` on both a class and its operation.

A named policy is a bean whose name is the policy name. Wrap a lambda in `BlockingAuthorizationPolicyAdapter` for an in-memory decision or `AsyncAuthorizationPolicyAdapter` when the decision returns a `CompletionStage`:

```java
@Bean("activeSubscription")
AuthorizationPolicy activeSubscription() {
    return new BlockingAuthorizationPolicyAdapter(principal -> principal.getClaims().stream()
        .anyMatch(claim -> claim.getType().equals("subscription") && claim.getValue().equals("active"))
            ? AuthorizationResult.success()
            : AuthorizationResult.failure("An active subscription is required."));
}
```

A policy named in `@Authorize` but not registered denies. A command denial returns 403 with the policy's reason (or Arc's built-in message) in the result's `authorizationFailureReason`, so keep secrets and internals out of it; a query denial carries no reason. Validators, filters and execution scopes read the caller from `getPrincipal()` on the command or query context.

## Identity details

Register exactly one provider to enable `GET /.cratis/me`. Keep the details tenant-independent.

```java
// WorkspaceIdentity.java: a public top-level record
public record WorkspaceIdentity(String displayName, String locale) { }
```

```java
// In a public @Configuration class
@Bean
public AsyncIdentityDetailsProvider<WorkspaceIdentity> identityDetails(UserProfiles profiles) {
    return new AsyncIdentityDetailsProvider<>() {
        @Override
        public Class<WorkspaceIdentity> getDetailsType() {
            return WorkspaceIdentity.class;
        }

        @Override
        public CompletionStage<IdentityDetails<WorkspaceIdentity>> provide(IdentityProviderContext context) {
            return profiles.find(context.getId()).thenApply(profile -> new IdentityDetails<>(
                profile != null,
                profile == null
                    ? new WorkspaceIdentity(context.getName(), "en")
                    : new WorkspaceIdentity(profile.displayName(), profile.locale())));
        }
    };
}
```

- `context.getClaims()` holds the principal's claims in order; the resolved tenant is appended under the configured claim type only when that exact claim is absent. With memberships for two tenants, the first `tenant_id` claim is the same whichever tenant the request selected, so never derive the tenant here. Serve tenant-specific permissions from an authorized query that reads `getTenantId()` from a `QueryContext` parameter.
- Returning an unauthorized result yields 403 and no cache cookie. The response carries `id`, `name`, `isAuthenticated`, `isAuthorized`, `roles` (merged with display-only roles from `new IdentityDetails<>(authorized, details, roles)`, never used for authorization) and `details`, plus `rehearsal` and `switching` when rehearsal switching is configured.
- KSP exports the details type from a public provider class or the declared return type of a public method in a public class, here the `@Bean` factory; it does not inspect the anonymous class body. A package-private factory or configuration class is skipped and the generated client lacks the type. When no public declaration exposes it, annotate the details record with `@ExportedType` (`io.cratis.arc.artifacts`).
- `ARCKSP0307` fails the build when the bound details type is raw, a wildcard, `Object`, a type variable, generic, nested, package-private, not a concrete class (interface, enum or abstract), a `java.` type, or has an unsupported property graph. Declare a public top-level record or class and bind it exactly.

## Tenant resolution and access

Choose strategies in configuration; no code is needed for the standard ones.

```properties
cratis.arc.tenancy.resolvers=header
cratis.arc.tenancy.required=true
```

Replace the default access check with an explicit membership decision. It runs for every request that resolved a tenant, including anonymous operations.

```java
@Bean
TenantAccessEvaluator tenantAccess() {
    return (tenantId, context) -> {
        ArcPrincipal principal = context.getPrincipal();
        return principal != null && principal.isAuthenticated() && principal.getClaims().stream()
            .anyMatch(claim -> claim.getType().equals("tenant_id") && claim.getValue().equals(tenantId.value()));
    };
}
```

`context.getPrincipal()` is the authenticated principal, including one produced by an authentication handler. A custom evaluator also decides for fixed and development selection; the built-in exemption no longer applies.

Write a resolver only when the standard strategies cannot express the mapping. A `TenantIdResolver` bean replaces the configured strategies; compose it with standard resolvers through `CompositeTenantIdResolver`, which takes the first nonblank result in list order.

```java
@Bean
TenantIdResolver tenantIdResolver(CustomDomains domains) {
    TenantIdResolver byDomain = context -> {
        String tenant = context.getHost() == null ? null : domains.tenantFor(context.getHost());
        return tenant == null ? null : TenantId.of(tenant);
    };
    return new CompositeTenantIdResolver(List.of(byDomain, new HeaderTenantIdResolver(new TenancyOptions())));
}
```

- The context offers `header(name)` (case-insensitive), `queryParameter(name)` (exact name, first value), `getHost()`, `claim(type)` (first nonblank value from explicit then principal claims), `getClaims()` and `getPrincipal()`. Return `null` to decline.
- Standard resolver classes: `HeaderTenantIdResolver`, `QueryStringTenantIdResolver` (or its identical short alias `QueryTenantIdResolver`), `ClaimTenantIdResolver`, `SubdomainTenantIdResolver`, `FixedTenantIdResolver`, `DevelopmentTenantIdResolver`. Each takes a `TenancyOptions` whose arguments are header name, query parameter name, claim type, base domain and fixed tenant id; trailing arguments may be omitted. The subdomain resolver throws `InvalidTenantBaseDomainException` for a base domain with fewer than two valid labels or an address literal.
- Pair a custom resolver with your own access evaluator; the default evaluator reasons about the configured strategies.
- `TenantId` wraps a string: `TenantId.of(value)`, `value()`, and the well-known `TenantId.NOT_SET`, `TenantId.DEFAULT` and `TenantId.DEVELOPMENT`; `isDefault()` is true for the first two.
- The resolved tenant reaches validators, filters and execution scopes as `getTenantId()` (a `String`, `null` when unresolved) on `CommandContext` or `QueryContext`. A static query method can declare a `QueryContext` parameter to read it. A command `handle` method cannot receive the command context; route tenant-aware command storage through the Spring Data integration's contextual resolvers (see `cratis-arc-spring-data-kotlin`). Arc does not install an ambient tenant scope around any handler.

## Ambient tenant scope

```java
void rebuildSummaries(TenantId tenantId, SummaryStore summaries) {
    // Runnable form
    TenantContextBridge.withTenant(tenantId, () ->
        summaries.rebuildFor(TenantContextBridge.currentTenant()));

    // Callable form returns a value
    int rebuilt = TenantContextBridge.withTenant(tenantId, () -> {
        return summaries.count();
    });
}
```

- `TenantContextBridge.withTenant` blocks the calling thread for the body; a nested call shadows the outer tenant and the outer value returns when the inner block ends.
- `TenantContextBridge.currentTenant()` returns `null` outside any scope; fail explicitly when a tenant is required.
- Use the bridge only on ordinary blocking threads. Never call it inside a command or query handler: Arc already runs Java handlers inside a coroutine, so pass the tenant to the store explicitly there. The tenant does not follow work handed to another thread or executor; open a new scope there.

## Development users and tenants

```java
@Bean
AsyncTenantsProvider developmentTenants() {
    return () -> CompletableFuture.completedFuture(List.of(
        new Tenant(TenantId.of("northwind"), new TenantName("Northwind Clinic"))));
}

@Bean
AsyncUsersProvider developmentUsers() {
    return () -> CompletableFuture.completedFuture(List.of(
        new User(new ArcPrincipal("sam@example.test", true, Set.of("operator")))));
}
```

`GET /.cratis/tenants` and `GET /.cratis/users` return the aggregated lists, or an empty array without providers. Several providers aggregate in `@Order`, coroutine providers ahead of these `CompletionStage` providers, and the first entry per tenant id or principal id wins. `User` takes optional details as a second argument. Arc's own layer leaves both routes anonymous, so keep these beans out of production configurations or restrict the paths at ingress.

To read the composed roster in a test or tool, wrap each provider with `new AsyncTenantsProviderAdapter(provider)` (or `new AsyncUsersProviderAdapter(provider)`), pass the list to `new TenantsProviderAggregator(...)` or `new UsersProviderAggregator(...)` (first entry per id wins) and call `provideBlocking()`, or `provideAsync(scope)` for a `CompletionStage` on a caller-owned coroutine scope.

## Trusted platform identity

After the ingress guarantees in the skill hold, set `cratis.arc.platform-identity.enabled=true` and supply the trust decision:

```java
@Bean
ArcPlatformIdentityTrust platformTrust(VerifiedIngress ingress) {
    return request -> ingress.isVerifiedPeer(request);
}
```

With an application-owned security chain, add the provided filter yourself:

```java
@Bean
SecurityFilterChain applicationChain(HttpSecurity http, ArcPlatformAuthenticationFilter filter) throws Exception {
    http.addFilterBefore(filter, AnonymousAuthenticationFilter.class);
    http.authorizeHttpRequests(rules -> rules.anyRequest().authenticated());
    http.exceptionHandling(errors -> errors.authenticationEntryPoint(
        (request, response, failure) -> response.setStatus(401)));
    return http.build();
}
```

Accepted submissions surface in Arc with the authentication scheme `MicrosoftIdentityPlatform` and unprefixed roles. Keep the `arcPlatformAuthenticationFilterRegistration` bean in place. Replacing the bean named `arcPlatformAuthenticationConverter` makes the application responsible for equivalent validation.

## Testing

Operation scenarios from `io.cratis.arc.testing` can select the tenant through a resolver; Java drives them through the blocking wrappers in `io.cratis.arc.testing.java` (scenario setup is in `cratis-arc-testing-kotlin`):

```java
CommandScenario<RegisterDevice> configured = new CommandScenario<>(module, RegisterDevice.class)
    .withTenantResolution(
        new HeaderTenantIdResolver(),
        new TenantResolutionContext(Map.of("x-cratis-tenant-id", "northwind")));

try (BlockingCommandScenario<RegisterDevice> scenario = new BlockingCommandScenario<>(configured)) {
    scenario.execute(new RegisterDevice("Lobby kiosk"));
}
```

- `QueryScenario` and `ObservableQueryScenario` offer the same `withTenantResolution`, plus `withTenant(id)` and `withPrincipal(principal)`. An optional third argument overrides the tenant namespace.
- `withTenantResolution` only calls the resolver. `tenancy.required`, the claim constraint and your `TenantAccessEvaluator` do not run, so a scenario never proves membership denial.
- Prove membership denial, the 400 for a missing required tenant, authentication handlers and platform ingress with a `@SpringBootTest(webEnvironment = WebEnvironment.RANDOM_PORT)` test that sends real HTTP requests.

## Not supported in this SDK

- Suspending contracts (`AuthenticationHandler`, `IdentityDetailsProvider`, `UsersProvider`, `TenantsProvider`, a lambda `AuthorizationPolicy`) — register the `Async*` interfaces or the policy adapters shown above; Arc adapts them.
- Coroutine tenant scope (`withTenant`, `currentTenant`, `currentTenantOrNotSet`) — use `TenantContextBridge`. It has no not-set sentinel lookup; compare against `null`.
- The sealed authentication outcome view — inspect `isAuthenticated()`, `getPrincipal()` and `getFailure()` on the result.
- Automatic ambient tenant scope around command and query handlers — pass the tenant from a `QueryContext` parameter to the store explicitly, and use the Spring Data integration's contextual resolvers for commands; never open `TenantContextBridge` inside a handler.

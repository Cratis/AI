# Authorize a command or query in Java

Use the `io.cratis.arc` Gradle plugin with a module name so KSP generates the operation metadata. The Spring Boot host uses `io.cratis:arc-spring-boot-starter`. Configure authentication first: map a verified credential to an `ArcPrincipal` with its actual subject, roles, claims and authentication scheme. With a custom Spring Security chain using Arc authentication handlers, install `ArcPlatformAuthenticationFilter` before `AnonymousAuthenticationFilter`. An `AsyncIdentityDetailsProvider` supplies client-facing identity details, not an authorization verdict.

## Declare admission on the operation

For sign-in alone put `@Authorize` on the command. In the JVM built-in evaluator even empty generated metadata requires an authenticated principal; use `@AllowAnonymous` for deliberately public access. Names below are illustrative.

```java
@Command
@Authorize(policy = "onDuty", schemes = {"Bearer"})
@Roles({"dispatcher", "supervisor"})
public record DispatchCrew(String zone) {
    public void handle() { /* schedule the crew */ }
}

// In Spring configuration:
@Bean("onDuty")
AuthorizationPolicy onDuty() {
    return new BlockingAuthorizationPolicyAdapter(p -> p.getClaims().stream()
        .anyMatch(c -> "duty".equals(c.getType()) && "active".equals(c.getValue()))
            ? AuthorizationResult.success() : AuthorizationResult.failure("Not on duty"));
}
```

Declare roles your application owns as classes that extend `Role` and register them as Spring beans, then write `@Roles(value = {}, types = Dispatcher.class)`; the roles and what each operation requires are at `GET /.cratis/authorization`. Mark a role class with `@SystemOwnerRole` when the role belongs to the organization that owns the solution. It is surfaced and assignable only in the system owner tenant. It grants the role to nobody, and it is not the same as `operatorOnly`.

After sign-in the evaluator requires the named policy, **any** listed role (exact match), then **any** listed scheme (case-insensitive). `@Authorize(roles = {"dispatcher", "supervisor"})` expresses the same role group. Repeated `@Roles` and inline roles flatten into alternatives, not cumulative requirements. Roles and schemes also accept comma-separated entries; whitespace around entries is ignored. `*` and `**` are reserved role names, not wildcards: requiring one fails handler registration, and `ArcPrincipal` drops them from its roles. For any signed-in caller use `@Authorize` alone. Empty lists impose no restriction of that kind. Without a policy name no policy runs; an unknown name denies. Use `AsyncAuthorizationPolicyAdapter` for a decision returning `CompletionStage<AuthorizationResult>`. Outside Spring, `AuthorizationPolicyRegistry.register("onDuty", policy)` on the registry instance registers the policy; `find("onDuty")` returns it or null. The default registry rejects blank and duplicate names.

```java
@ReadModel
@Roles("dispatcher")
public record CrewStatus(String status) {
    @AllowAnonymous
    public static CrewStatus publicStatus() { return new CrewStatus("Service available"); }
}
```

On a query method or command `handle`, **any** authorization declaration replaces the class rule wholesale. An unannotated method inherits it. Do not combine anonymous and restrictive declarations on the same element or repeat `@AllowAnonymous` on both class and operation. Anonymous bypasses the metadata evaluator, not host security or custom filters.

## Check resources and live access

Named policies receive only the principal. For a decision that needs the command, query arguments or tenant, register an authorization filter bean. In these examples `Access` is application code: check the verified subject against authoritative records scoped to the resource and tenant; deny when the key or record is missing or lookup fails. If the filter serves multiple operations, explicitly scope its decision to the intended ones.

```java
@Bean
AuthorizationCommandFilter crewWrites(Access access) {
    return new BlockingAuthorizationCommandFilterAdapter(c ->
        !(c.getCommand() instanceof DispatchCrew cmd) ||
        access.canDispatch(c.getPrincipal(), c.getTenantId(), cmd.zone())
            ? CommandResult.success(c.getCorrelationId())
            : CommandResult.unauthorized(c.getCorrelationId()));
}

@Bean
AuthorizationQueryFilter crewReads(Access access) {
    return new BlockingAuthorizationQueryFilterAdapter(q -> access.canOpen(q)
        ? QueryResult.success(q.getCorrelationId()) : QueryResult.unauthorized(q.getCorrelationId()));
}

@Bean
BlockingObservableQueryEmissionGuard liveAccess(Access access) {
    return emission -> access.canStillDeliver(emission)
        ? ObservableQueryEmissionVerdict.ALLOW : ObservableQueryEmissionVerdict.DENY_AND_TERMINATE;
}
```

Authorization filters run before ordinary filters. For asynchronous checks use `AsyncAuthorizationCommandFilterAdapter` or `AsyncAuthorizationQueryFilterAdapter` with a stage of the corresponding result. Test denied calls through the pipeline: the authorization flag must be false, with no handler effect or query data.

The emission guard runs on the first and subsequent deliveries. Look up **current** access using the subscription principal, tenant, query name and arguments; do not mutate emission data. Use `SUPPRESS` to skip only this delivery, not to revoke the subscription. For asynchronous lookup implement `GuardObservableQueryEmission.guard(context)` returning `CompletionStage<ObservableQueryEmissionVerdict>`. The most restrictive verdict wins; a guard failure terminates. Test revocation after opening, before the next delivery.

## Trusted background work

For an independently initiated server job pass an explicit least-privilege principal to `new CommandExecutionOptions(correlationId, jobPrincipal, serviceResolver)` (or `new QueryExecutionOptions(correlationId, jobPrincipal, serviceResolver)` for a query). Do not replace an incoming caller with that principal. With Arc's Chronicle integration, reactor-returned commands normally inherit the event's causing identity without roles. Put `@ExecuteCommandsAsSystem(roles = {"dispatcher"})` on the reactor class only when those returned commands need the system principal. Role names are trimmed and cannot be blank. The annotation does not elevate independently invoked commands.

## Not supported in this SDK

- Configurable undeclared-operation fallback or guest-aware named policy: use a shared filter for an application baseline; an intentionally guest-accessible operation needs `@AllowAnonymous` plus a separate guest check. Protect direct host routes separately.
- Recorded-state policy or emission-guard helper: load authoritative keyed state in the filter or guard above. An admission read is not write-time concurrency control.
- Authorization-driven row narrowing: apply access predicates in the query's data source before count, sort and paging.
- Credential scope ceiling: verify the credential and enforce its exact scopes at the trusted boundary in addition to Arc authorization.
- Approval handoff: route the request through an explicit approval workflow before executing the protected command.
- Resource-free requirement marker for binding failures: enforce principal-only rules at the host and do not interpret failed binding as an authorization verdict for a bound operation.

# Host an Arc application with Java and Spring Boot

## Contents

- Start the host
- Configuration
- Authentication
- Identity details and development rosters
- Introspection and built-in routes
- Serve a frontend
- Not supported in this SDK

## Start the host

Arc mounts on Spring Boot through its starter. The Gradle plugin generates the endpoint adapters at build time and supplies the Kotlin tooling it needs; the application writes only Java. Names are illustrative. Resolve plugin and dependency versions through the project’s build configuration.

```kotlin
plugins {
    java
    id("io.cratis.arc")
    id("org.springframework.boot")
    id("io.spring.dependency-management")
}

dependencies {
    implementation("io.cratis:arc-spring-boot-starter")
    implementation("org.springframework.boot:spring-boot-starter-webmvc")
}
```

```java
@SpringBootApplication
public class DispatchApplication {
    public static void main(String[] args) {
        SpringApplication.run(DispatchApplication.class, args);
    }
}
```

Optional modules: `io.cratis:arc-spring-data-jpa`, `io.cratis:arc-spring-data-mongodb`, `io.cratis:arc-openapi-spring-boot-starter`, `io.cratis:arc-observability-spring-boot-starter` for their respective integrations. For an event-sourced host choose `io.cratis:cratis` instead of registering Arc twice; `io.cratis:arc-chronicle-spring-boot-starter` is the narrower Chronicle integration. Configure the client using `cratis-chronicle-connect-application`.

Routes are the prefix, the package segments and the operation name in kebab case; commands are `POST`. Keep all package segments by default and skip only a known package prefix, in both the host property and the plugin. A model mistake surfaces at build time as an `ARCKSP` compiler error. For a smoke test publish an explicitly public, finite query:

```java
@io.cratis.arc.artifacts.ReadModel
@io.cratis.arc.authorization.AllowAnonymous
public record DispatchStatus(String state) {
    @io.cratis.arc.queries.Path("/api/dispatch/status")
    public static DispatchStatus[] current() {
        return new DispatchStatus[] {new DispatchStatus("ready")};
    }
}
```

Start with `./gradlew bootRun`; `curl -fsS http://localhost:8080/api/dispatch/status` should return query data containing `ready`. If missing, inspect `/.cratis/queries` for the generated query, then check its route and proxy settings. Service beans alone do not publish routes.

## Configuration

All keys are Spring Boot properties under `cratis.arc`.

| Key | Default | Effect |
| --- | --- | --- |
| `endpoints.route-prefix` | `api` | Prefix for conventional routes. |
| `endpoints.segments-to-skip-for-route` | `0` | Leading package segments omitted from routes. |
| `endpoints.include-command-name-in-route`, `endpoints.include-query-name-in-route` | `true` | Append the operation name to its route. |
| `endpoints.enable-query-http-method` | `true` | Accept HTTP `QUERY` alongside GET. |
| `correlation-header` | `X-Correlation-ID` | Correlation request and response header. |
| `correlation-enabled` | `true` | Set `false` when the application owns correlation itself. |
| `expose-exception-details` | profile-derived | Unset: on only for the `dev`, `development` or `local` profile. |
| `request-timeout` | `30s` | Async request and first-result ceiling. |
| `coroutine-parallelism` | `4` | Concurrently executing Arc requests. |
| `coroutine-queue-capacity` | `256` | Admitted requests waiting to execute. |
| `overload-retry-after-seconds` | `5` | `Retry-After` when admission is exhausted. |
| `maximum-request-body-bytes` | `1048576` | Largest command or `QUERY` body. |
| `command-scope-completion-timeout` | `5s` | Timeout for each command execution-scope completion. |
| `command.maximum-caller-allowed-severity` | `Warning` | Highest validation severity a caller may let through. |
| `command.ignore-caller-allowed-severity` | `false` | Ignore the caller's severity header. |
| `platform-identity.enabled` | `false` | Forwarded platform identity headers; see below. |
| `identity-cookie-secure-policy` | `auto` | `always`, `never` or `auto` (secure on HTTPS and every non-development profile). |
| `tenant-header`, `tenancy.*` | header resolver | See `cratis-arc-isolate-tenant`. |
| `spring-data.jpa.command-transactions-enabled`, `spring-data.mongodb.command-transactions-enabled` | `false` | See `cratis-arc-connect-storage`. |

Observable queries, under `observable-queries`: `wait-for-first-result-timeout` (`30s`), `keep-alive-interval` (`30s`, zero disables), `connection-timeout` (`30m`), `maximum-connections` (`1000`), `maximum-subscriptions-per-connection` (`100`), `outbound-buffer-capacity` (`64`), `maximum-inbound-message-size` (`65536`), `overload-retry-after-seconds` (`5`), `web-socket-enabled` (`true`), `allowed-origins` (empty: same origin only).

The Gradle `cratisArc` extension describes the same routes to the proxy generator and must match the host: `endpoints.routePrefix`, `endpoints.segmentsToSkip`, `endpoints.includeCommandNames`, `endpoints.includeQueryNames`, `endpoints.enableQueryHttpMethod`. Other extension options: `moduleName` (defaults to the project name), `dependencyVersion`, `manageDependencies` (`true`: adds the runtime and processor dependencies), and `proxies.enabled`, `proxies.outputDirectory` (unset skips generation), `proxies.removeStaleGeneratedFiles`, `proxies.segmentsToSkip`, `proxies.useProxyFileSuffix`, `proxies.mapType(...)`, `proxies.mapPackage(...)`.

For example, to deploy behind `/dispatch` set `cratis.arc.endpoints.route-prefix=dispatch` and `cratisArc.endpoints.routePrefix.set("dispatch")`. For browser subscriptions add Spring WebSocket to the runtime and, only for a separate trusted frontend, set `cratis.arc.observable-queries.allowed-origins[0]=https://dispatch.example`. The first-result limit bounds HTTP snapshots; the connection timeout bounds SSE lifetime (zero disables it). Exhausted connections return 503; an excess hub subscription on SSE POST returns 429.

- **Tenant selection:** `tenancy.resolvers` is ordered (`fixed`, `header`, `query`, `claim`, `subdomain`, `development`). `tenancy.header-name` falls back to `tenant-header` (`x-cratis-tenant-id`); `query-parameter-name` defaults to `tenantId`, `claim-type` to `tenant_id`, `base-domain` to empty and `fixed-tenant-id` to `development` (all under `tenancy`). For a tenant-required service set `cratis.arc.tenancy.required=true` to reject missing selection (default false). `constrain-to-authenticated-claims` defaults to true and constrains selection when matching claims exist; it is not proof of membership when none exist.
- **Pipeline beans:** expose a named `AuthorizationPolicy` via `new BlockingAuthorizationPolicyAdapter(policy)` or its async counterpart; return a `CommandFilter` via `new BlockingCommandFilterAdapter(filter)` for a shared command check. Register command completion work as a `CommandExecutionScope` via `new BlockingCommandExecutionScopeAdapter(scope)` or `AsyncCommandExecutionScopeAdapter`. A bean of the blocking interface alone is not the runtime adapter.
- **Tracing:** the observability starter needs a non-noop Micrometer `ObservationRegistry`. `observability.enabled`, `observability.correlation-logging-enabled` (MDC), and `observability.correlation-baggage-enabled` (OpenTelemetry baggage) default to true. For example set `cratis.arc.observability.correlation-baggage-enabled=false` to keep correlation out of outgoing baggage.
- **Serialization:** keep Arc’s mapper configuration. Outside Spring, populate a `ConcurrentDerivedTypeRegistry` with `ArcArtifactModuleRegistry.registerDerivedTypes(module, registry)` and use `ArcObjectMapper.create(registry)` for generated polymorphic payloads. To retain custom Jackson configuration, use the returned copy from `ArcObjectMapper.configure(jsonMapper, registry)` with a `tools.jackson.databind.json.JsonMapper`.

## Authentication

Java handlers implement `AsyncAuthenticationHandler`; all handler beans form one chain in Spring `@Order`. Returning `AuthenticationResult.ANONYMOUS` lets the next handler run; success or failure is terminal. A rejected credential answers 401; a principal without permission answers 403.

```java
@Bean
@Order(10)
AsyncAuthenticationHandler bearerAuthentication(TokenVerifier tokens) {
    return context -> {
        String header = context.header("Authorization");
        if (header == null) {
            return CompletableFuture.completedFuture(AuthenticationResult.ANONYMOUS);
        }
        return tokens.verify(header).thenApply(verified -> verified == null
            ? AuthenticationResult.failed(AuthenticationFailureReason.of("invalid-token"))
            : AuthenticationResult.succeeded(
                new ArcPrincipal(verified.name(), true, verified.roles(), verified.subject(), List.of(), "Bearer")));
    };
}
```

`TokenVerifier` is application-owned and must verify signature, issuer, audience and lifetime.

- With Spring Security on the classpath, Arc maps the request's `Authentication` into an `ArcPrincipal` (authorities prefixed `ROLE_` become roles). Without it, Arc uses the servlet principal. Prefer the framework's authentication when the application already has it.
- Forwarded platform identity headers are ignored unless `cratis.arc.platform-identity.enabled=true` and an `ArcPlatformIdentityTrust` bean verifies the ingress boundary on each request. The default trust policy rejects everything; never return true unconditionally.

## Identity details and development rosters

One `AsyncIdentityDetailsProvider<T>` bean enables `GET /.cratis/me`:

```java
record StaffDetails(String displayName) { }

@Bean
AsyncIdentityDetailsProvider<StaffDetails> identityDetails() {
    return new AsyncIdentityDetailsProvider<>() {
        @Override
        public Class<StaffDetails> getDetailsType() {
            return StaffDetails.class;
        }

        @Override
        public CompletionStage<IdentityDetails<StaffDetails>> provide(IdentityProviderContext context) {
            boolean authorized = context.getClaims().stream()
                .anyMatch(claim -> claim.getType().equals("role") && claim.getValue().equals("dispatcher"));
            return CompletableFuture.completedFuture(
                new IdentityDetails<>(authorized, new StaffDetails(context.getName())));
        }
    };
}
```

An unauthorized result refuses application entry in the frontend; it protects no command or query.

`AsyncTenantsProvider` and `AsyncUsersProvider` beans feed `/.cratis/tenants` and `/.cratis/users` for development tooling; without them both return an empty array. Each is a single-method interface returning a `CompletionStage` of the list of `Tenant` (`TenantId.of(...)`, `TenantName`) or `User` (an `ArcPrincipal` and optional details). Scope these beans to a development profile: the rosters authenticate nobody, and Arc serves them anonymously.

For example, a development configuration can expose a known test principal and tenant without registering an authentication handler:

```java
@Bean @Profile("dev")
AsyncUsersProvider users() {
    return () -> CompletableFuture.completedFuture(List.of(new User(
        new ArcPrincipal("Dispatcher", true, Set.of("dispatcher"), "dispatch-test", List.of(), "test"))));
}
@Bean @Profile("dev")
AsyncTenantsProvider tenants() {
    return () -> CompletableFuture.completedFuture(List.of(
        new Tenant(TenantId.of("north"), new TenantName("North"))));
}
```

## Introspection and built-in routes

Arc's own layer serves `GET /.cratis/commands`, `/.cratis/queries`, `/.cratis/users`, `/.cratis/tenants` and `/.cratis/identity-details/schema` anonymously by default; restrict them with a Spring Security chain or at the ingress on deployed hosts. `cratis.arc.introspection.enabled=false` unmaps `/.cratis/commands`, `/.cratis/queries` and `/.cratis/authorization`. `cratis.arc.introspection.roles=a,b` requires an authenticated caller with one of those roles, even in Development. When it is unset, the catalogs stay anonymous, the manifest requires sign-in outside Development, and Arc logs a startup warning outside Development. `/.cratis/users`, `/.cratis/tenants` and the identity-details schema are not affected. `/.cratis/me` requires an authenticated principal. `/.cratis/queries/health` requires authentication whenever authentication handlers are registered.

To list the registered endpoints in code, inject `IntrospectionService` (`io.cratis.arc.introspection`): `getCommands()` and `getQueries()` return the same descriptors the two listing routes serve.

`QueryHealthTracker.snapshot()` reports current connections and subscriptions; `observe()` streams changes. Protect both GET and QUERY on the health path: this is caller data, not a liveness probe. Use Actuator for readiness. The OpenAPI starter serves the generated OpenAPI 3.1 document at `/v3/api-docs` and `/.cratis/openapi.json`.

The document is built once at startup from the generated modules and follows `cratis.arc.endpoints`:

- It lists every command (`POST`), its `/validate` sibling, every query (`GET`), the identity-details schema and, with an identity provider, `/.cratis/me`. The optional `QUERY` method and conventional controllers are not included.
- Enums are numeric with names in `x-enumNames`; concepts appear as their underlying scalar; secured operations reference a `Bearer` scheme and carry `x-roles`, `x-policy` and `x-authenticationSchemes`.
- It describes Arc's default wire format. To replace it, declare your own `ArcOpenApiDocument` bean: Arc skips generation and serves yours on both routes. With your own `io.swagger.v3.oas.models.OpenAPI` bean alone, Arc neither generates nor serves a document, so serve yours yourself. A handler you map on one of the routes wins for that route only; the document is still generated and served on the other. Inject either type to read the generated document.

The observability starter (`io.cratis:arc-observability-spring-boot-starter`) records these Micrometer observations, each tagged `arc.operation` and `arc.outcome`, plus `arc.artifact` (the command class) or `arc.query` (the query name):

| Observation | Covers |
| --- | --- |
| `arc.command` | Command execution and validation |
| `arc.query` | One-shot queries |
| `arc.observable.query` | Live query subscriptions |
| `arc.authentication` | Authentication handlers |
| `arc.identity.details` | Identity detail providers |

The correlation filter gives every servlet request one correlation id, Arc endpoints and ordinary `@RestController` routes alike, and presents it as the correlation request header even when the client sent none.

- On the servlet thread read it with `ArcCorrelation.of(request)` (`io.cratis.arc.springboot`, request attribute `ArcCorrelation.ATTRIBUTE`); it is null when correlation is disabled.
- MDC holds it under `arc.correlation_id` only on the servlet thread while the filter chain runs.
- Arc work that resumes on another thread reads `getCorrelationId()` from the `CommandContext` or `QueryContext`. MDC is re-bound on each resume only while the observability starter's correlation logging is on; do not rely on servlet MDC after such a handoff.

## Serve a frontend

Package built assets in `src/main/resources/static/`; verify `/index.html` and a generated API request separately. Configure client-side navigation fallback at the ingress for frontend paths only; never rewrite `/.cratis`, the API prefix or streaming upgrades to HTML.

## Not supported in this SDK

- No Arc-owned listener, port groups or controller opt-out. Use Boot’s listener, omit unneeded controllers, and separate deployments or route at ingress when isolation is required. For non-HTTP work inject the application service rather than starting MVC.
- No Arc static-file policy, explorer label formatter or OpenAPI dialect switch. Use Spring resource handling or a static host; adapt the generated document for downstream tools.
- Signed AuthProxy forwarding and on-behalf verification are default-off `cratis.arc.forwarded-identity` and `cratis.arc.on-behalf-of`; availability is on once an `AvailabilityOptions` bean exists (`cratis-screenplay-availability`). No built-in workload/session/personal-token verifier or caller-kind endpoint groups: authenticate those credentials at a trusted boundary and enforce operation policy in the application. Unsigned forwarding does not establish delegation.
- No Arc switch for hiding only identity discovery or serving an event-model viewer. Disable or restrict the catalogs with `cratis.arc.introspection.*`; restrict other diagnostic paths with Spring Security or ingress, and keep model exploration outside the public host.
- No host read-protection rollout or sampling controls. Enforce the required checks at the decision boundary rather than assuming startup checks or sampling protect it.
- No Arc calendar zone switch, graph-view integration or MCP host surface. Supply the business zone explicitly, and use a separately owned graph or tool service if needed.

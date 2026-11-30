# Bind a Java host to its Chronicle environment

## Contents

- Setup
- Configuration keys
- Refuse a missing binding
- Namespace resolution
- Explicit namespace for background work
- Prove the binding
- Inspect stores and namespaces
- Gotchas
- Not supported in this SDK

Names such as `warehouse`, `contoso`, `fixture-probe`, `FixtureSeeded` and the `binding.*` properties are illustrative.

## Setup

- A Spring Boot host depends on `io.cratis:chronicle-spring-boot-starter`. It binds the `cratis.chronicle` properties and contributes an `IChronicleClient` bean and an `IEventStore` bean. It also contributes a `Chronicle` facade bean, whose `getEventStore()` returns that same store.
- A host without Spring depends on `io.cratis:chronicle`. It has no configuration binding: the application reads its own environment variables and passes the values to the client.
- Java calls go through the blocking facade in `io.cratis.chronicle.java` (`BlockingChronicleClient`, `BlockingEventStore`). The facade has no coroutines.
- Registering the client for the first time, TLS and authentication belong to `cratis-chronicle-connect-application`.

## Configuration keys

In a Spring Boot host, supply these keys as environment variables from the deployment's secret provider. Keep them out of the checked-in `application.yml`.

| Property | Environment variable | When unset |
| --- | --- | --- |
| `cratis.chronicle.connection-string` | `CRATIS_CHRONICLE_CONNECTION_STRING` | The development connection: `localhost:35000` with the development client credentials |
| `cratis.chronicle.event-store` | `CRATIS_CHRONICLE_EVENT_STORE` | The literal store name `Default` |
| `cratis.chronicle.namespace` | `CRATIS_CHRONICLE_NAMESPACE` | `Default`. Used only by the `fixed` strategy |
| `cratis.chronicle.namespace-resolution.strategy` | `CRATIS_CHRONICLE_NAMESPACE_RESOLUTION_STRATEGY` | `fixed`. The other values are `http-header`, `subdomain` and `authentication` |
| `cratis.chronicle.namespace-resolution.http-header` | `CRATIS_CHRONICLE_NAMESPACE_RESOLUTION_HTTP_HEADER` | `x-cratis-tenant-id` |
| `cratis.chronicle.namespace-resolution.claim` | `CRATIS_CHRONICLE_NAMESPACE_RESOLUTION_CLAIM` | `tenant_id` |
| `cratis.chronicle.registration-timeout` | `CRATIS_CHRONICLE_REGISTRATION_TIMEOUT` | `30s`. How long start-up waits for artifact registration before it logs a warning and continues |

Precedence follows Spring's normal property-source order: command-line arguments and system properties win over environment variables, and environment variables win over `application*.yml`. A `ChronicleOptions` bean declared in code replaces the starter's options, so its connection string wins over every property. When a host reaches the wrong server, look for such a bean first.

Without Spring, the values are whatever the application reads. `BlockingChronicleClient.connect(ChronicleOptions.fromConnectionString(value))` creates the client, and the event store name and namespace are passed to `getEventStore(name, namespace)`. If you omit the namespace, the client uses `Default`.

Connection-string values for local work:

- `ChronicleOptions.development()` and `ChronicleConnectionString.Companion.getDEVELOPMENT()` both give `localhost:35000` with the development client credentials.
- A connection string without user information, such as `chronicle://localhost:35000`, still authenticates as the development client. For a local kernel that runs without authentication, add `?auth=none`.
- This SDK skips TLS validation unless the connection string says `skipTlsValidation=false`, so the development kernel's self-signed certificate is accepted without any option. Put `?skipTlsValidation=false` on every non-local connection string. The TLS details are in `cratis-chronicle-connect-application`.

## Refuse a missing binding

The starter falls back to the development connection without logging anything. In Spring Boot, check the binding in an `ApplicationContextInitializer`. It runs after every property source is loaded and before any bean is created, so it runs before the client connects:

```java
public final class RequireChronicleBinding
        implements ApplicationContextInitializer<ConfigurableApplicationContext> {

    @Override
    public void initialize(ConfigurableApplicationContext context) {
        var environment = context.getEnvironment();
        if (environment.matchesProfiles("local")) return;

        if (isBlank(environment.getProperty("cratis.chronicle.connection-string")))
            throw new IllegalStateException("Missing Chronicle connection string");
        if (isBlank(environment.getProperty("cratis.chronicle.event-store")))
            throw new IllegalStateException("Missing Chronicle event store name");

        // Only where exactly one server is allowed in this environment.
        var allowedHost = environment.getProperty("binding.chronicle-host");
        if (allowedHost == null) return;
        int allowedPort = environment.getRequiredProperty("binding.chronicle-port", Integer.class);

        ChronicleConnectionString parsed;
        try {
            parsed = ChronicleConnectionString.Companion.parse(
                environment.getProperty("cratis.chronicle.connection-string"));
        } catch (IllegalArgumentException invalid) {
            // No cause: the parser's message can echo part of the value.
            throw new IllegalStateException("Invalid Chronicle connection string");
        }
        if (parsed.isSrv() || parsed.getAddresses().size() != 1
                || !parsed.getHost().equalsIgnoreCase(allowedHost) || parsed.getPort() != allowedPort)
            throw new IllegalStateException("Chronicle connection string points at an unexpected server");
    }

    private static boolean isBlank(String value) {
        return value == null || value.isBlank();
    }
}
```

Register it in `main` with `application.addInitializers(new RequireChronicleBinding())` before `application.run(args)`.

- **Done when:** removing either setting outside the local profile stops startup with its fixed missing-setting message without logging credentials. If you supply a custom `ChronicleOptions` bean, validate the values that actually reach the client.
- **If the host still starts:** check that the initializer is added to the `SpringApplication` that actually runs. A `@SpringBootTest` context does not run `main`.
- **Without Spring:** apply the same checks to the values your application reads, before `BlockingChronicleClient.connect`. `ChronicleOptions.fromConnectionString` throws `IllegalArgumentException` for a malformed value. Rethrow it as a fixed message without the cause.

With automatic registration enabled, the starter's application-ready listener waits up to `registration-timeout`. If a transient outage outlasts the timeout, startup continues with a warning and the client keeps retrying. A terminal `ChronicleConnectionFailed` during the wait (such as rejected credentials or an incompatible kernel) propagates and fails startup. The timeout is not a bean-creation failure; require the fixture before declaring the binding verified.

## Namespace resolution

The injected `IEventStore` asks the namespace resolver on every call, so the same bean serves each request from that request's namespace.

| Strategy | Setting | Resolves to | Falls back to `Default` when |
| --- | --- | --- | --- |
| Fixed | `strategy: fixed` and `namespace` | The configured name | never |
| HTTP header | `strategy: http-header`, optionally `http-header` | The first value of the header, verbatim | There is no request, or the header is missing or blank |
| Subdomain | `strategy: subdomain` | The first label of the request's server name, when the name has more than two labels | There is no request, or the name has two labels or fewer |
| Authenticated claim | `strategy: authentication`, optionally `claim` | The claim on the Spring Security principal, read through its `getClaims()` or `getAttributes()` | Nobody is authenticated, the user is anonymous, or the principal has no such claim |

For tenant-only paths, reject missing or unauthorized tenants before using the store, rather than accepting `Default`. Use a tenant header only if a trusted proxy strips callers' copies and sets it; use the subdomain resolver only with validated hosts and trusted forwarding.

A custom resolver is a bean of type `IEventStoreNamespaceResolver`, the single-method interface in `io.cratis.chronicle.namespaces`. When you declare it, the starter's own resolver backs off, and `namespace` and `namespace-resolution.*` are ignored:

```java
@Bean
IEventStoreNamespaceResolver chronicleNamespaceResolver(TenantContext tenants) {
    return () -> tenants.currentNamespace();
}
```

- `resolve()` runs on every store call, so keep it cheap.
- Never return a blank name. Return a namespace you have checked against the caller's identity.

When Arc hosts the application, Arc's Chronicle integration obtains the store for the tenant Arc resolved. See `cratis-arc-isolate-tenant`.

## Explicit namespace for background work

Scheduled jobs, start-up tasks, executor threads and admin tools have no request, so every per-request strategy gives `Default`. Obtain the store for a named namespace instead. This bypasses the resolver:

```java
@Component
public class TenantProbe {
    private final IChronicleClient client;
    private final ChronicleProperties properties;

    public TenantProbe(IChronicleClient client, ChronicleProperties properties) {
        this.client = client;
        this.properties = properties;
    }

    public boolean hasFixture(String namespace) {
        var store = new BlockingEventStore(client.getEventStore(properties.getEventStore(), namespace));
        return store.getEventLog().hasEventsFor("fixture-probe");
    }
}
```

Without Spring, call `client.getEventStore("warehouse", "contoso")` on the `BlockingChronicleClient`.

## Prove the binding

Run this inside a request that carries the tenant signal you are checking: the header, the token or the host name. `FixtureSeeded` is the `@EventType` record seeded only in this environment.

```java
@Component
public class BindingCheck {
    private final IEventStore eventStore;

    public BindingCheck(IEventStore eventStore) {
        this.eventStore = eventStore;
    }

    public boolean matches(String expectedStore, String expectedNamespace) {
        var store = new BlockingEventStore(eventStore);   // a new wrapper per check: see Gotchas
        return expectedStore.equals(store.getName())
            && expectedNamespace.equals(store.getNamespace())
            && !store.getEventLog()
                .getForEventSourceIdAndEventTypes("fixture-probe", FixtureSeeded.class)
                .isEmpty();
    }
}
```

- **Done when:** `matches("warehouse", "contoso")` returns `true` for a `contoso` caller, and the equivalent call passes for every other tenant that matters.
- **If the name or namespace differs:** fix the property or the resolver. A namespace of `Default` means the tenant signal never reached the resolver.
- **If the name and namespace match but the fixture is missing:** the host reached a different server than intended. Re-check the connection string's source.
- Report only the three results, never the connection string.
- Each `AppendedEvent` in the result has `getContext()` (sequence number, event type, namespace) and `getContent()` (the event as JSON) when you need to compare the fixture's payload.
- With auto-registration on, the starter logs `Chronicle artifacts registered with event store '<name>'` once registration finishes. It confirms the store name only.

## Inspect stores and namespaces

Use these to spot a misspelt store or tenant. Chronicle creates names on first use, so a typo shows up as an extra entry, not as an error.

```java
List<String> stores = new BlockingChronicleClient(client).getEventStores();
List<String> namespaces = NamespacesServiceJavaBridge.getAll(eventStore.getNamespaces());
```

- `client` is the injected `IChronicleClient` and `eventStore` the injected `IEventStore`. Never close a `BlockingChronicleClient` that wraps it, because closing the wrapper disposes the shared client.
- `getNamespaces()` lists every namespace in the store, whichever namespace the store was resolved for.

## Gotchas

- **`BlockingEventStore` captures the namespace on first use.** Its event log, transactional sequence, read models, reactors and reducers are created on first access and then kept. `getName()` and `getNamespace()` are read on every call. A wrapper kept in a singleton field therefore reports the current caller's namespace while it reads and writes the first caller's events. With per-request resolution, create the wrapper per request or job.
- **Both defaults look healthy.** An unset connection string reaches `localhost:35000`, and an unset event store writes to a store named `Default`.
- **The header value is not checked.** If a request carries several header values, the resolver uses the first one. The value is not split or trimmed, so `contoso,fabrikam` becomes one namespace with that name.
- **Thread hand-offs lose the tenant.** The request and the Spring Security context are bound to the thread. Work passed to `@Async` methods, executors or parallel streams resolves to `Default`. Pass the namespace along and use an explicit store.
- **Subdomain resolution uses the server name the servlet request reports.** Behind a proxy, configure forwarded-header handling so that it sees the public host. Any third-level host counts, including `www.example.com`.
- **Never log the parsed value.** `ChronicleConnectionString.toString()`, and therefore `ChronicleOptions.toString()`, render the user, password, API key and certificate password. The parser's exception messages can contain parts of the value.

## Not supported in this SDK

- **Named connection fallback** (a connection injected by an orchestrator): map the orchestrator's variable to `CRATIS_CHRONICLE_CONNECTION_STRING` in the deployment.
- **Derived event store name:** set `cratis.chronicle.event-store` in every environment, or pass the name to `getEventStore`.
- **Ambiguous header rejection:** let the trusted proxy set exactly one value, or validate the header in a custom resolver.
- **Development-fallback warning and header trust warning:** use the start-up check above.
- **Health check:** the starter has none. Use the fixture check above for readiness, and treat the registration-timeout warning as an outage.
- **Credential-safe rendering:** this SDK has none. Report only presence, `isSrv()`, the address count, and the host and port you compared.
- **Java constant for the `Default` namespace:** the Kotlin `EventStoreNamespaceName.default` is not callable from Java. Compare with `DefaultEventStoreNamespaceResolver.INSTANCE.resolve()` or the literal `"Default"`.

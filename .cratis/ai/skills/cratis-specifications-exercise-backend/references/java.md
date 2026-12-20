# Exercise a Java backend

## Contents

- Prerequisites
- Default path: a command scenario with Chronicle
- Command scenario
- Command result assertions
- Appended events and seeding
- Query scenario
- Observable queries and asynchronous bridges
- Event scenario without a kernel
- Read models and reactors
- Running kernel and HTTP host
- Gotchas
- Not supported in this SDK

Names in the examples are illustrative.

## Prerequisites

For Arc JVM in-process command and query pipeline setup, use `cratis-arc-testing-kotlin` (where installed). Use this reference for Chronicle-specific assertions and real-store or HTTP integration.

- Put `io.cratis:arc-testing` on the test classpath for command and query scenarios. The Java bridges are in `io.cratis.arc.testing.java`; the configurable scenarios (`CommandScenario`, `QueryScenario`, `ObservableQueryScenario`) are in `io.cratis.arc.testing`.
- For commands that append Chronicle events, the application already depends on `io.cratis:arc-chronicle-spring-boot-starter`. It registers a scenario extension through `ServiceLoader`, so every `CommandScenario` gets an in-memory event log without Spring Boot or a kernel.
- For event-sequence specs without Arc, put `io.cratis:chronicle-testing` on the test classpath.
- Scenarios take the generated artifact module, `io.cratis.arc.generated.<ModuleName>ArcArtifactModule`, where `<ModuleName>` is the `cratisArc { moduleName }` (or `arc.moduleName` KSP argument) of the build.
- Any JUnit version works; the result assertions throw `AssertionError` themselves.

Names in the examples are illustrative.

## Default path: a command scenario with Chronicle

Configure a `CommandScenario`, wrap it in the closeable `BlockingCommandScenario`, execute once, close, then assert on the result and on the configured scenario's Chronicle state.

```java
final class when_withdrawing_funds {
    private final BankingArcArtifactModule module = new BankingArcArtifactModule();

    @Test
    void appends_the_withdrawal() {
        var configured = new CommandScenario<>(module, Withdraw.class)
            .withReadModelForKey(AccountBalance.class, "account-1", new AccountBalance(100));
        try (var scenario = new BlockingCommandScenario<>(configured)) {
            scenario.execute(new Withdraw("account-1", 40))
                .shouldSucceed()
                .shouldHaveNoResponse();
        }
        var withdrawn = ChronicleCommandScenarios.chronicle(configured)
            .shouldHaveAppendedEvent("account-1", FundsWithdrawn.class);
        assertEquals(40, withdrawn.amount());
    }

    @Test
    void refuses_a_missing_account() {
        var configured = new CommandScenario<>(module, Withdraw.class)
            .withReadModel(AccountBalance.class, null);
        try (var scenario = new BlockingCommandScenario<>(configured)) {
            scenario.execute(new Withdraw("missing", 40))
                .shouldHaveValidation(null, null, ValidationResultReasons.DEPENDENCY_UNAVAILABLE);
        }
        ChronicleCommandScenarios.chronicle(configured).shouldHaveNoAppendedEvents();
    }
}
```

The command here is an `@Command record Withdraw(@CommandKey String accountId, int amount)` whose `handle(AccountBalance balance)` returns a `FundsWithdrawn` event. A returned event is appended, not returned as the response, so `shouldHaveNoResponse()` holds.

## Command scenario

Construct `new CommandScenario<>(module, Command.class)` (the normal case) or `new CommandScenario<>(handler)` for a hand-written `CommandHandler`. A command missing from the module fails construction with `ScenarioSetupException`. Every method below returns the scenario; configure everything before constructing the bridge.

- `addService(Type.class, instance)`: supply a dependency the handler, validator or filter resolves; `withServices(ScenarioServiceResolver)` replaces the whole set (`ScenarioServiceResolver.builder().put(Type.class, instance).build()`).
- `withPrincipal(new ArcPrincipal(name, isAuthenticated, Set.of(roles...)))`: the caller for authorization; the default is `ArcPrincipal.anonymous()`.
- `addPolicy(name, new BlockingAuthorizationPolicyAdapter(principal -> new AuthorizationResult(principal.isInRole("Teller"))))`: register a named policy the command requires; `AsyncAuthorizationPolicyAdapter` takes a `CompletionStage`-returning policy.
- `withTenant(tenantId)` or `withTenant(tenantId, namespace)`: tenant context; the namespace defaults to the tenant id.
- `withTenantResolution(new HeaderTenantIdResolver(), new TenantResolutionContext(Map.of("X-Cratis-Tenant-Id", "tenant-one")))`: exercise the host's tenant resolver; an optional third argument fixes the namespace.
- `withReadModel(Type.class, instance)` / `withReadModelForKey(Type.class, key, instance)`: pin a command-side read model; `null` pins deliberate absence. The keyed form resolves only for that key, so it also proves the command carries the right key.
- `addReadModelResolver(resolver)`: a `CanResolveReadModelForCommand` when the instance must be computed.
- `addValidator(new BlockingCommandValidatorAdapter(validator))`, `addModelValidator(...)`, `addConceptValidator(...)`, `addConceptExclusion(...)`: add rules that the host normally registers; they compose with the default validation filter.
- `addFilter`, `addScope`, `addResponseHandler`, `addContextValuesProvider`: add pipeline parts the host normally registers (Java adapters such as `BlockingCommandFilterAdapter` wrap blocking implementations).
- `withCorrelationId(uuid)`: a fixed correlation id; the default is random.
- `withAllowedValidationSeverity(severity)`: the highest severity that still lets the command run; the default follows the command's warnings-as-errors setting, and `null` means only errors block.
- `withExposedExceptionDetails(false)`: hide exception messages as production does; they are exposed by default so `shouldHaveExceptionMessage` can match.
- `withSerializationRoundTrip(false)`: skip the JSON round trip of command and response (on by default); turn it off only when the spec deliberately bypasses the wire shape.
- `addExtension(extender)` / `extension(Type.class)`: register or fetch a `CommandScenarioExtender`; the Chronicle one is registered automatically.

Bridge: `new BlockingCommandScenario<>(configured)` (also `(module, Command.class)` or `(handler)`, each with an optional thread count). `execute(command)` runs the full pipeline; `validate(command)` runs authorization and validation without the handler or scopes. Both return `CommandScenarioResult`.

## Command result assertions

All return the result for chaining unless noted. Chain stage assertions to pin which stage decided: `shouldBeAuthorized().shouldBeInvalid()`.

- `shouldSucceed()` / `shouldFail()`: the overall outcome; never stop at `shouldFail()`.
- `shouldBeValid()` / `shouldBeInvalid()`: validation feedback of any severity, or a refusal. `shouldBeInvalid()` fails when every result is `dependencyUnavailable`, because then no rule ran.
- `shouldHaveValidation(member, message, reason)`: returns the first matching `ValidationResult`; pass `null` for criteria you do not care about. The message matches by containment. Shorter overloads take `(member)` and `(member, message)`.
- Reasons are the `ValidationResultReasons` constants: `RULE`, `VALIDATOR_FAILED`, `DEPENDENCY_UNAVAILABLE`, `MALFORMED_REQUEST`, `CONSTRAINT_VIOLATION`, `CONCURRENCY_VIOLATION`.
- `shouldBeAuthorized()` / `shouldBeUnauthorized()`: the authorization outcome.
- `shouldHaveErrors()` / `shouldHaveNoErrors()` / `shouldHaveExceptionMessage(text)`: retained exception messages.
- `shouldHaveResponse(Type.class)` returns the typed response (it checks only type and non-null; assert its fields yourself); `shouldHaveNoResponse()`.
- `ChronicleCommandScenarios.shouldHaveConstraintViolation(result, constraintId)` and `shouldHaveConcurrencyViolation(result)` / `(result, eventSourceId)`: Chronicle append rejections; each returns the `ValidationResult`.
- `getResult()` exposes the raw `CommandResult`; `summary()` gives a readable outcome for custom failures.

## Appended events and seeding

`ChronicleCommandScenarios.chronicle(configured)` returns the scenario's `ChronicleCommandScenario`; `ChronicleCommandScenarios.givenChronicle(configured)` is a shortcut for `chronicle(configured).given()`.

- `given().events(eventSourceId, event1, event2)`: ordered prior history; repeat for more sources, or use `given().forEventSource(id).events(...).and()`.
- `given().constraintViolation(constraintId, message)` (optionally with a details map) or `given().concurrencyViolation(eventSourceId, expected, actual)`: make the next append fail, then assert it with the result assertions above.
- `shouldHaveAppendedEvent(eventSourceId, Type.class)` / `shouldHaveAppendedEvent(Type.class)`: assert exactly one appended event of that type and return it typed for value assertions.
- `shouldHaveAppendedEvents(count)` / `shouldHaveNoAppendedEvents()`: the exact number this scenario appended.
- `getAppendedEvents()`: ordered `ChronicleScenarioEvent` records (`getEventSourceId()`, `getEvent()`, `getSequenceNumber()`) for order-sensitive or per-source assertions.

Given events are excluded from the appended list, and a rejected append never appears in it.

## Query scenario

```java
var configured = new QueryScenario<AccountBalance>(
        module, new FullyQualifiedQueryName("com.example.banking.AccountBalance.byId"))
    .addService(AccountBalanceReader.class, new FakeAccountBalanceReader(new AccountBalance(100)));
try (var query = new BlockingQueryScenario<>(configured)) {
    query.perform(Map.of("id", "account-1"))
        .shouldSucceed()
        .shouldHaveData(new AccountBalance(100));
}
```

- The query name is the read model's fully qualified class name plus the query method name. A missing query fails construction with `ScenarioSetupException`. `new QueryScenario<>(performer)` takes a hand-written `QueryPerformer`.
- Seed by supplying the query's services with `addService`; there is no event projection and no read-model pin for queries.
- Configuration mirrors commands: `withPrincipal`, `addPolicy`, `withTenant`, `withTenantResolution`, `withCorrelationId`, `withAllowedValidationSeverity`, `withExposedExceptionDetails`, `addValidator` (`BlockingQueryValidatorAdapter`), `addModelValidator`, `addConceptValidator`, `addConceptExclusion`, `addFilter`, `addRenderer`, `addReadModelInterceptor`.
- `withSerializationRoundTrip(false)` turns off both round trips; `withArgumentSerializationRoundTrip` and `withResultSerializationRoundTrip` set them separately.
- `perform()`, `perform(arguments)`, `perform(arguments, new QueryPaging(page, pageSize))`, `perform(arguments, paging, new QuerySorting(field, QuerySortDirection.DESCENDING))`.
- Assertions: `shouldSucceed`, `shouldHaveData(expected)` or `shouldHaveData(Type.class)` (returns the data), `shouldHavePaging(page, size, totalItems)`, `shouldBeReady`, `shouldHaveChangeSet` / `shouldHaveNoChangeSet`, `shouldBeValid` / `shouldBeInvalid`, `shouldHaveValidation(member, message, reason)`, `shouldBeAuthorized` / `shouldBeUnauthorized`, `shouldHaveErrors` / `shouldHaveNoErrors` / `shouldHaveExceptionMessage`.

## Observable queries and asynchronous bridges

There is no blocking observable bridge. Use `AsyncObservableQueryScenario` with a `JavaAsyncScope`; close the scope yourself, because the asynchronous bridges borrow it.

```java
var configured = new ObservableQueryScenario<List<AccountBalance>>(
    module, new FullyQualifiedQueryName("com.example.banking.AccountBalance.all"));
try (var owner = JavaAsyncScope.owningExecutorService(Executors.newSingleThreadExecutor())) {
    new AsyncObservableQueryScenario<>(configured, owner)
        .collectAsync(1, 2_000)
        .toCompletableFuture().get(5, TimeUnit.SECONDS)
        .shouldSucceed()
        .shouldHaveEmissionCount(1);
}
```

- `collectAsync(maximumEmissions[, timeoutMillis[, arguments[, paging[, sorting[, transferMode]]]]])`: the count is a cap, and the timeout (5 seconds unless given) covers opening and collecting. `collect(..., onSuccess, onFailure)` returns a cancellable `ObservableQueryScenarioHandle` instead.
- Result: `shouldSucceed()` (does not require an emission), `shouldHaveEmissionCount(n)`, `shouldHaveData(index, expected)`, `shouldTerminateUnauthorized()`, `shouldFail()` (returns the opening failure), `getEmissions()`.
- `addEmissionGuard` adds per-emission guards. Observable collection has no serialization round trip.
- `AsyncCommandScenario` and `AsyncQueryScenario` take the same constructor sources as the blocking bridges plus the scope, and return `CompletionStage` from `execute`/`validate`/`perform`. Await every stage before asserting. `JavaAsyncScope.usingExecutor(executor)` borrows an executor without shutting it down.

## Event scenario without a kernel

For append behaviour alone, `chronicle-testing` gives an in-memory event sequence. Its suspending and Kotlin-class APIs are not callable from Java, so drive it through `BlockingEventSequence`, and seed preconditions as ordinary appends.

```java
var scenario = new EventScenario();
var eventLog = new BlockingEventSequence(scenario.getEventSequence());
eventLog.append("account-1", new AccountOpened("Ada"));
AppendResult result = eventLog.append("account-1", new FundsDeposited(50));
assertTrue(result.isSuccess());
assertEquals(1L, eventLog.getTailSequenceNumber());
assertFalse(eventLog.getForEventSourceIdAndEventTypes("account-1", FundsDeposited.class).isEmpty());
```

- `new EventScenario()` uses the event store `testing` and namespace `default`; `new EventScenario(store, namespace)` sets both.
- `append(id, event[, options])`, `appendMany(id, events)` (returns one `AppendResult` per event), `hasEventsFor(id)`, `getTailSequenceNumber([id])`, `getNextSequenceNumber()`, `getFromSequenceNumber(n)`.
- `scenario.getEventLog()` exposes `getEvents()` (stored events with `getContext()` and JSON `getContent()`), `getCount()`, `isRedacted(sequenceNumber)` and `clear()`; `scenario.eventSourceIds()` and `scenario.reset()` also work.
- The append serializes with the real client serializer and resolves the event type, so unserializable events and missing concept adapters fail here as against a kernel.

## Read models and reactors

The read-model and reactor scenarios are not callable from Java. Reducer and reactor handler methods are plain methods, so call them directly for the decision:

```java
var balance = new AccountBalanceReducer().opened(new AccountOpened("Ada"));
assertEquals(0, balance.amount());
```

Declarative projections, delivery and persistence need a running kernel.

## Running kernel and HTTP host

- Connect with `BlockingChronicleClient.connect(ChronicleOptions.development())` (closeable) and isolate each test class with its own store: `client.getEventStore(uniqueStoreName)`.
- `store.getEventLog()` is a `BlockingEventSequence` with the same queries as above, against the real store.
- An append can return before read models catch up. Await a bounded application or host notification tied to the observer and append under test before asserting the keyed model. Do not poll or sleep. Without such a notification this harness cannot prove observer completion.
- HTTP: use the host's Spring Boot test support (`@SpringBootTest`, `@AutoConfigureMockMvc`, `MockMvc`) against the generated endpoints, and assert the command result JSON (`isSuccess`, `validationResults`, `exceptionMessages`).

## Gotchas

- Set read-model pins, tenant, services and Chronicle givens on the `CommandScenario` before constructing `BlockingCommandScenario`; read Chronicle state from that same configured scenario. A bridge built from `(module, Command.class)` gives you no handle for either.
- `ChronicleCommandScenarios.chronicle(...)` throws `ScenarioSetupException` when the Chronicle starter is not on the test classpath.
- Given events do not build read models: the scenario has no projection engine. Pin every read model the command injects. Without a pin, a required parameter fails with `dependencyUnavailable`, while an `Optional` parameter observes `Optional.empty()`.
- Given events go to the `default` namespace. A scenario with `withTenant(...)` writes to that tenant's namespace and does not see them.
- A read-model type can be pinned once without a key or once per key, not both. Pins win over a `FALLBACK` resolver added with `addReadModelResolver`; a pinned type that an added `DECLARED` resolver also claims throws `MultipleReadModelResolversForCommandException`.
- `shouldHaveAppendedEvent` requires exactly one match; use `getAppendedEvents()` when the same type is appended more than once.
- Appended events accumulate across executions of one scenario. Execute once per scenario.
- Assert a dependency failure with `shouldHaveValidation(null, null, ValidationResultReasons.DEPENDENCY_UNAVAILABLE)`, not `shouldBeInvalid()`.
- Close blocking bridges with try-with-resources and close a `JavaAsyncScope` explicitly; cancellation stops cooperative work only, not arbitrary blocking code.
- `EventScenario`'s in-memory sequence never reports constraint or concurrency violations.

## Not supported in this SDK

- Fixing the clock or pinning a generated value: make the time or id source a handler dependency and supply a fixed one with `addService`.
- Exact-rejection, operation and compensation assertions: assert reason, member or message with `shouldHaveValidation`.
- Tail sequence number, completed stream or event routes on the command scenario: assert through `getAppendedEvents()`, or use a running kernel.
- Decision reads and competing appends: arrange the outcome with `given().constraintViolation(...)` / `concurrencyViolation(...)`, and prove real enforcement against a running kernel.
- Slice, decision and validator checks without the pipeline, authorization and wiring checks, occurrence and graph scenarios: use the command scenario (`validate(...)` with `shouldBeUnauthorized()` for authorization). Constructing from the generated module already proves the command is registered. For a direct decision, call the handler in the project’s test runner.
- `EventScenario.given`, `eventsOf`, `shouldHaveAppended*` and constraint or concurrency fidelity: use `BlockingEventSequence` queries, and use a running kernel for enforcement.
- Read-model scenario (reducers, projections, strictness, seeding) and reactor scenario (produced effects, batches, redelivery): call reducer and reactor methods directly, and use a running kernel for projections and delivery.
- Observer completion waits and a kernel fixture: use the application or host integration setup above.

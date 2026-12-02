# Java: Arc scenarios

## Contents

- Setup
- Default path
- Bridges
- Configure from Java
- Chronicle appends
- Not supported in this SDK
- Gotchas

Names in the examples are illustrative.

## Setup

- A Java application still applies the Arc Gradle plugin (Kotlin and KSP), so the build generates `io.cratis.arc.generated.<ModuleName>ArcArtifactModule`.
- Add `io.cratis:arc-testing` and JUnit Jupiter to Gradle's `testImplementation` configuration using the project's dependency management. Java-facing specs live in `src/test/java`.
- With `io.cratis:cratis` or `io.cratis:arc-chronicle-spring-boot-starter` in the application, every command scenario gets the in-process Chronicle event log.

## Default path

In `for_OpenTicket/when_opening_a_ticket.java`, configure a `CommandScenario`, then wrap it in the closeable blocking bridge. Assume `OpenTicket` allows agents and appends a `TicketOpened` record.

```java
class when_opening_a_ticket {
    @Test
    void appendsTheOpenedEvent() throws Exception {
        var configured = new CommandScenario<>(new SupportArcArtifactModule(), OpenTicket.class)
            .withPrincipal(new ArcPrincipal("agent-7", true, Set.of("agent")));
        try (var scenario = new BlockingCommandScenario<>(configured)) {
            scenario.execute(new OpenTicket("ticket-1", "Printer offline"))
                .shouldBeAuthorized()
                .shouldBeValid()
                .shouldSucceed();
        }
        var opened = ChronicleCommandScenarios.chronicle(configured)
            .shouldHaveAppendedEvent("ticket-1", TicketOpened.class);
        assertEquals(new TicketOpened("Printer offline"), opened);
    }
}
```

## Bridges

- `BlockingCommandScenario` and `BlockingQueryScenario` take a configured scenario, a module plus command class or query name, or a single handler or performer, and an optional parallelism. They own a bounded dispatcher: always close them.
- `AsyncCommandScenario`, `AsyncQueryScenario` and `AsyncObservableQueryScenario` take a `JavaAsyncScope` and return `CompletionStage`. `JavaAsyncScope.usingExecutor(executor)` borrows an executor; `JavaAsyncScope.owningExecutorService(executor)` shuts it down on close. The bridges borrow the scope: close the scope yourself.
- Observable: `collectAsync(maximumEmissions)`, with overloads for timeout, arguments, paging, sorting and transfer mode, returns a stage; timeout and cancellation cancel the stage. `collect(..., onSuccess, onFailure)` returns a handle whose `cancel()` stops upstream work; cancellation and timeout invoke neither callback, so use `collectAsync` when completion matters.

## Configure from Java

- The scenario types live in `io.cratis.arc.testing`; the bridges live in `io.cratis.arc.testing.java`. Arrange on the underlying scenario using the Arrange catalog, then call the bridge.
- Use the `Class` forms: `addService(Type.class, instance)`, `withReadModel(View.class, view)`, `withReadModelForKey(View.class, "ticket-1", view)`, `extension(MyExtender.class)`.
- Overloads exist for `withTenant`, `withTenantResolution`, `perform` and `shouldHaveValidation`; pass `null` for criteria you skip. To pin a business rejection, assert authorization and then use `shouldHaveValidation("subject", null, ValidationResultReasons.RULE)`, not just `shouldBeInvalid()`. For intentional absence, match `DEPENDENCY_UNAVAILABLE` instead.
- `withServices(ScenarioServiceResolver.builder().put(Type.class, instance).build())` replaces the set; `ScenarioServiceResolver.empty()` clears it. On a resolver, use `toBuilder()` to copy registrations, `put(Type.class, instance)` for a new resolver, or `resolve(Type.class)`, `contains(Type.class)` and `getSize()` to inspect registrations.
- Query names: `new FullyQualifiedQueryName("com.example.support.TicketView.byId")`. For a one-shot query, `withSerializationRoundTrip(false)` disables both argument and result-data round trips; use `withArgumentSerializationRoundTrip(false)` or `withResultSerializationRoundTrip(false)` for just one. Serialization failures throw through the blocking bridge or complete the asynchronous stage exceptionally rather than returning a scenario result.
- `withTenantResolution` only sets tenant context from the supplied resolver; `withExposedExceptionDetails(false)` only sets a pipeline context flag. Test tenant rejection and exception redaction over HTTP.
- Implement pipeline parts with the Java adapters in `io.cratis.arc.java`: `BlockingAuthorizationPolicyAdapter` or `AsyncAuthorizationPolicyAdapter` for `addPolicy`, `Blocking`/`Async` `CommandValidatorAdapter`, `QueryValidatorAdapter`, `ModelValidatorAdapter`, `CommandFilterAdapter`, `QueryFilterAdapter`, `CommandExecutionScopeAdapter` and `CommandResponseValueHandlerAdapter`. Read-model resolvers implement `BlockingReadModelForCommandResolver`; emission guards implement `BlockingObservableQueryEmissionGuard`. Register them on the scenario before constructing the bridge.

## Chronicle appends

The Kotlin extension functions are static methods on `io.cratis.arc.chronicle.ChronicleCommandScenarios`. For a refusal, queue it explicitly; seeding history alone does not reject an append. In `for_OpenTicket/when_the_append_conflicts.java`, run the same otherwise authorized, valid command:

```java
class when_the_append_conflicts {
    @Test
    void refusesWithoutAppending() throws Exception {
        var configured = new CommandScenario<>(new SupportArcArtifactModule(), OpenTicket.class)
            .withPrincipal(new ArcPrincipal("agent-7", true, Set.of("agent")));
        var chronicle = ChronicleCommandScenarios.chronicle(configured);
        chronicle.given().concurrencyViolation("ticket-1", 0L, 1L);
        try (var scenario = new BlockingCommandScenario<>(configured)) {
            var result = scenario.execute(new OpenTicket("ticket-1", "Printer offline"));
            result.shouldBeAuthorized();
            ChronicleCommandScenarios.shouldHaveConcurrencyViolation(result, "ticket-1");
        }
        chronicle.shouldHaveNoAppendedEvents();
    }
}
```

`givenChronicle(scenario)` and `shouldHaveConstraintViolation(result, constraintId)` are on the same class; `shouldHaveAppendedEvent(eventSourceId, Type.class)` and `getAppendedEvents()` are on `ChronicleCommandScenario`.

## Not supported in this SDK

- Calling `execute`, `validate`, `perform` or `collect` on a scenario directly: they suspend. Use a bridge.
- A blocking observable bridge: use `AsyncObservableQueryScenario.collectAsync(...)` and wait on the stage.
- The reified helper forms: use the `Class` forms.

## Gotchas

- Configure everything, including Chronicle givens, pins and tenant resolution, on the `CommandScenario` before constructing the bridge.
- `ScenarioSetupException` means the scenario itself is misconfigured, not that the code under test failed: the command or query is not in the module (not annotated, wrong module, wrong query name), a handler could not be registered, or the Chronicle extension is not configured.
- Commands and read models declared in test sources are only generated when the build adds `kspTest("io.cratis:arc-ksp")`.
- A null scope or owner is not supported; an untyped `null` is also ambiguous between constructor overloads.

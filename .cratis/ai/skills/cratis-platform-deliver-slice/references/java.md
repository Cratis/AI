# Deliver a slice in a Java application

## Contents

- Layout
- Setup
- State change
- Event source
- State view
- Reactions
- Specifications
- Gates
- Inspecting
- Not supported in this SDK

Java runs on the JVM SDK: Spring Boot hosts it, and Arc generates the endpoints and the TypeScript
client from your Java records when the code compiles. All names below (`permits`, `IssuePermit`,
`PermitIssued`) are illustrative; use the application's own.

## Layout

The `Cratis.Java` template puts the backend slice in a lower-case package under the base package. The
screen keeps the `<Module>/<Feature>/<Slice>/` folder at the repository root.

```text
src/main/java/<base>/permits/issuing/PermitId.java          shared concept, feature level
src/main/java/<base>/permits/issuing/issue/                 command, event types, validator, reactor of the slice
src/main/java/<base>/permits/issuing/listing/               read model, reducer or projection, queries
src/main/java/<base>/ChronicleConfiguration.java            Chronicle artifact list (see Setup)
src/main/kotlin/<base>/PackageMarker.kt                     keep: lets the generated Kotlin compile beside Java
Permits/Issuing/Issue/IssueDialog.tsx                       the screen of the slice
Permits/Issuing/Issuing.tsx                                 composition page: mounts every slice screen
build/generated/arc-proxies/                                generated client, never edited
```

Use one public top-level type per file. The screen imports generated types as `Api/<Name>`, because the
template maps `Api` to `build/generated/arc-proxies`.

## Setup

Keep the template's build. It applies `java`, Kotlin/JVM with the Spring plugin, KSP, the
`io.cratis.arc` Gradle plugin and Spring Boot, and depends on `io.cratis:cratis` and `kotlin-reflect`.
You write no Kotlin, but Arc's KSP processor generates Kotlin handlers from the Java sources, so do not
remove the Kotlin plugin, KSP or `PackageMarker.kt`.

- `cratisArc { moduleName = "..." }` names the generated module `io.cratis.arc.generated.<moduleName>ArcArtifactModule`.
  Specifications need it.
- `cratisArc { endpoints { routePrefix; segmentsToSkip } }` and `cratisArc { proxies { outputDirectory;
  segmentsToSkip; removeStaleGeneratedFiles } }` control routes and the client folders. Keep
  `cratis.arc.endpoints.segments-to-skip-for-route` in `application.properties` equal to
  `segmentsToSkip`.
- `cratis.chronicle.event-store` in `application.properties` names the event store.
- Keep the template's `dependencyManagement` override for `kotlinx-coroutines-core` and
  `kotlinx-coroutines-core-jvm`. Spring Boot otherwise downgrades it, and startup fails with
  `NoSuchMethodError`.
- For tests, add `io.cratis:arc-testing` and `spring-boot-starter-test` to the test configuration and
  enable JUnit Platform.

**Artifact registration (gotcha).** The template declares its own `ChronicleOptions` bean in
`ChronicleConfiguration`, with an explicit `KnownClientArtifacts` list. This keeps a packaged jar the
same as a development run. Because of that bean, Chronicle does not scan: **add every new event type,
read model, reducer, reactor, projection and constraint** to the list as
`JvmClassMappingKt.getKotlinClass(X.class)`. A missing entry builds and passes command specifications,
but the artifact is never registered. Read models that a command handler injects must be listed too.
An application without its own `ChronicleOptions` bean scans the Spring Boot application package, or
`cratis.chronicle.artifact-packages`, instead.

## State change

```java
@EventType
public record PermitIssued(String holder, LocalDate validUntil) {}

@Command
@AllowAnonymous                                   // illustrative; protect real commands (cratis-arc-authorize-request)
public record IssuePermit(@CommandKey PermitId permitId, String holder, LocalDate validUntil) {
    public PermitIssued handle() {
        return new PermitIssued(holder, validUntil);
    }
}
```

- `@Command` is from `io.cratis.arc.artifacts`. Arc generates the endpoint and the proxy from it, so you
  write no controller. `handle` may return the value directly or as `CompletionStage<T>` (the template
  uses the async form). Parameters are Spring services: mark them `@FromServices`, or leave them
  unannotated so Spring resolves them.
- **Returned events.** Return one `@EventType` value, or a non-empty `List` or array of them. Arc appends
  them to the command key's event source in one atomic append. Do not inject the event log to append
  inside `handle`. A value without `@EventType` in an event collection fails before anything is
  appended.
- **Response value.** Return `kotlin.Pair<Response, Event>`, for example
  `new Pair<>(permitId, new PermitIssued(...))`. The event is appended and the other value goes to the
  client. A response may send exactly one value to the client. Two possible client values fail
  compilation (`ARCKSP0109`). `CommandResponseValues.of(...)` also combines values, but it is untyped,
  so the generated client gets no response type. Prefer `Pair`.
- **Refusal.** Return a `ValidationResult` (`ValidationResult.error("message", List.of("member"))` from
  `io.cratis.arc.results`), or throw an exception that implements
  `io.cratis.arc.validation.ValidationFailure` (`getValidationResults()`). Either one becomes validation
  feedback and nothing is appended. Any other exception is an error result, not a rule.
- **Input validation.** Implement `BlockingCommandValidator<IssuePermit>` (`getCommandType()`,
  `validate(command, context)` returns `List<ValidationResult>`). Register it as a Spring
  `@Bean CommandValidator<IssuePermit>` wrapped in `new BlockingCommandValidatorAdapter<>(...)` (see
  `cratis-arc-validation-kotlin` where installed).
- **Rule over stored state.** Add a read-model parameter to `handle`, such as
  `handle(PermitQuota quota)` or `Optional<PermitQuota>` when the model may not exist yet. Arc resolves
  it from the read model whose key is the command key. Throughout this reference, "list" means the
  artifact list in Setup: add the read model to it. For capacity and status rules, see
  `cratis-chronicle-protect-decision`.
- **Uniqueness.** Use an `@Constraint` class that implements `IConstraint`:
  `builder.unique(u -> { UniqueConstraintBuilderJavaBridge.on(u, PermitIssued.class, "holder").withMessage("..."); })`;
  the block lambda picks the `Consumer` overload.
  A violation becomes an error validation result with reason `constraintViolation`, and nothing is
  appended. Add the constraint to the artifact list.
- **Concurrency scopes.** Return `EventsWithConcurrencyScopes.builder().event(sourceId, evt)
  .concurrencyScope(sourceId, ConcurrencyScopeBuilder::withEventSourceId).build()` only when the
  decision needs per-source scopes. Every event in it must be routed.
- **Event metadata defaults.** Put `@CommandEventSourceType`, `@CommandEventStreamType`,
  `@CommandEventStreamId` and `@CommandEventSubject` on the command only when all of its events share
  those values. Without them, Chronicle's defaults apply.
- **Secret field.** The causation of an appended event records only the command type and its key, never
  other field values, so there is no not-audited marker and none is needed. Never make a secret the
  command key.

## Event source

- Mark exactly one record component `@CommandKey` (`io.cratis.arc.artifacts`). Two keys fail
  compilation (`ARCKSP0106`). The key must be a `String`, `UUID`, number or concept wrapping one of
  them. A shared concept is a record that implements
  `io.cratis.fundamentals.concepts.ConceptAs<String>`; its `value` component supplies `value()`.
- Arc captures the key before validation and the handler run. Returning a plain event without a usable
  key gives an error validation result (`reason` `rule`, `reasonDetail` `commandKey`); no source is
  guessed.
- Derived key: implement `CommandKeyProvider` (`Object commandKey()`) instead of the annotation.
  Returning `null` means the command has no key.
- Another entity: return `new EventForEventSourceId(otherId, event)` (`io.cratis.chronicle.eventSequences`),
  alone or mixed in a list with plain events. Plain events use the command key and wrapped events keep
  their own source. The whole list is appended atomically.
- Identifier generated in the handler: the key was captured before the handler ran, so route the event
  explicitly and return the id:
  `return new Pair<>(id, new EventForEventSourceId(id.getValue(), new PermitIssued(...)));`.

## State view

```java
@io.cratis.arc.artifacts.ReadModel                 // Arc: exposes the static queries
@io.cratis.chronicle.readModels.ReadModel          // Chronicle: stores it
@AllowAnonymous
public record Permit(String id, String holder, LocalDate validUntil) {
    public static List<Permit> all(@FromServices Chronicle chronicle) {
        return chronicle.readModels(Permit.class);
    }
    public static Flow.Publisher<List<Permit>> live(@FromServices IEventStore store) {
        return ReadModelsJavaBridge.observeMaterializedInstancesPublisher(store.getReadModels(), Permit.class, 0, 50);
    }
}

@Reducer
public final class PermitReducer {
    public Permit issued(PermitIssued event, Permit state, EventContext context) {
        return new Permit(context.getEventSourceId(), event.holder(), event.validUntil());
    }
}
```

- The read model needs **both** `@ReadModel` annotations. Add the read model and its reducer or
  projection to the artifact list.
- **Projection (default).** Write a class that implements `IProjectionFor<Permit>`, with
  `define(builder)` calling `builder.from(PermitIssued.class)` (auto-maps same-named properties) or
  `builder.from(PermitIssued.class, b -> b.<String>set("holder").toProperty("holder"))`. The
  model-bound form puts `@FromEvent(eventType = ...)`, `@FromEventSourceId`,
  `@RemovedWith(eventType = ...)` and `@Passive` on the read model class (see
  `cratis-chronicle-project-view` for the Java parts that exist).
- **Reducer.** A method takes `(event, current state, optional EventContext)` and returns the new state.
  The state is `null` before the first event.
- **Snapshot query.** A `public static` method on the read model returns `T`, `List<T>` or
  `CompletionStage<...>`. `Chronicle` (`io.cratis.chronicle.spring`) gives `readModels(type)` and
  `readModel(type, key)`. `@Path("/api/...")` (`io.cratis.arc.queries`) overrides the generated route.
- **Observable query.** Return `java.util.concurrent.Flow.Publisher<List<T>>`, never
  `org.reactivestreams.Publisher`. Use the bridge shown above, which is cold per subscriber, or an
  `ObservableState<T>`.
- **Paging and sorting.** By default the client's paging and sorting are applied in memory to the
  returned list. For collections that grow without bound, page at the store (`cratis-arc-page-query` where installed).

## Reactions

A reactor is a class annotated with `@Reactor` (`id`, and `eventSequence`, which defaults to the event
log). Each handler method takes `(event, optional EventContext)`. Spring constructor injection works
whether or not the class is a `@Component`. Add the reactor to the artifact list.

- **Returning events.** Returning an `@EventType` value, an `EventForEventSourceId` or a `List` of them
  appends them atomically. Bare events go to the source of the triggering event. `void` and `null` are
  ignored. **Returning a command does nothing**: the Java SDK never treats a reactor's return value as a
  command.
- **Follow-up command.** Inject `ChronicleCommandSideEffectHandler` (`io.cratis.arc.chronicle`) and hand
  the command to the Arc pipeline explicitly. The command is authorized and validated like any other:

```java
@Reactor
@ExecuteCommandsAsSystem(roles = {"permit-automation"})  // only when the command requires roles
public class ExpiryReactor {
    private final ChronicleCommandSideEffectHandler commands;
    public ExpiryReactor(ChronicleCommandSideEffectHandler commands) { this.commands = commands; }

    @OnceOnly
    public void expiryDue(PermitExpiryDue event, EventContext context) {
        CommandResult<?> result = commands
            .executeAsync(new ExpirePermit(new PermitId(event.permitId())), ExpiryReactor.class, context)
            .toCompletableFuture().join();
        if (!result.isSuccess()) throw new IllegalStateException(result.toString());
    }
}
```

- `executeAsync` accepts one command or a non-empty aggregate in which every element is a command: a
  `List`, an array, a `Pair` or `CommandResponseValues.of(...)`. The commands run in order and stop at the
  first failure. Each one is a separate top-level execution, so an earlier success stays durable. Make
  the commands idempotent. Throwing marks the event as failed, so Chronicle redelivers it.
- **System roles.** Without `@ExecuteCommandsAsSystem`, a command runs as the event's causing identity
  with **no roles**. A known identity with a subject authenticates; an unset or unknown identity does
  not. Grant exactly the roles the follow-up needs. Blank roles are rejected.
- **Once-only.** `@OnceOnly` (`io.cratis.chronicle.observation`) on the class keeps the reactor out of
  every replay. On a method, it skips only that handler during a replay. It does not prevent
  redelivery after a failure.
- **Received facts.** Point the reactor at the per-source inbox with
  `@Reactor(eventSequence = "inbox-<source store>")`. Register the forwarding at start-up with
  `EventStoreSubscriptionsServiceJavaBridge.subscribe(store.getEventStoreSubscriptions(), "<id>",
  "<source store>", b -> EventStoreSubscriptionBuilderJavaBridge.withEventType(b, X.class))`. This is
  idempotent per subscription id.
- **Outside input.** A scheduled job or webhook executes the existing command through Arc
  (`cratis-arc-invoke-command` where installed). It never appends the event itself.

## Specifications

Command scenarios run the real Arc pipeline in process, with an in-memory event log. No Chronicle
kernel and no Spring context are involved.

```java
class when_issuing_a_permit {
    @Test
    void appends_one_issued_event_without_a_response() {
        var configured = new CommandScenario<>(new PermitsArcArtifactModule(), IssuePermit.class);
        ChronicleCommandScenario chronicle = ChronicleCommandScenarios.chronicle(configured);
        var id = new PermitId("permit-1");
        try (var scenario = new BlockingCommandScenario<>(configured)) {
            scenario.execute(new IssuePermit(id, "Ada", LocalDate.of(2030, 1, 1)))
                .shouldSucceed().shouldHaveNoResponse();
        }
        chronicle.shouldHaveAppendedEvents(1);
        chronicle.shouldHaveAppendedEvent("permit-1", PermitIssued.class);
    }
}
```

- **Arrange.** `chronicle.given().events(sourceId, e1, e2)` and `.forEventSource(id).events(...)` set
  up history, which assertions exclude. `.constraintViolation(id, message)` and
  `.concurrencyViolation(...)` force a rejected append. `configured.withReadModel(T.class, value)` and
  `.withReadModelForKey(T.class, key, value)` pin decision state. `addService(type, instance)`,
  `addValidator(...)` and `withPrincipal(...)` supply the rest. Configure all of this **before** creating
  the `BlockingCommandScenario`, or use `AsyncCommandScenario` for asynchronous tests.
- **Assert.** Result: `shouldSucceed`, `shouldFail`, `shouldBeAuthorized`, `shouldBeUnauthorized`,
  `shouldBeValid`, `shouldBeInvalid`, `shouldHaveValidation(member, message, reason)`,
  `shouldHaveResponse(type)`, `shouldHaveNoResponse`. Events: `shouldHaveAppendedEvent(type)` or
  `(sourceId, type)`, `shouldHaveAppendedEvents(n)`, `shouldHaveNoAppendedEvents()`. Violations:
  `ChronicleCommandScenarios.shouldHaveConstraintViolation(result, id)`. For a refusal, assert both
  the validation and `shouldHaveNoAppendedEvents()`.
- **Reducers and reactors.** Java has no read-model or reactor scenario harness. Instantiate the reducer
  or reactor and call its handler methods with constructed events in a plain JUnit test. Assert the
  returned state, or the returned events. Projections and model-bound read models cannot be proven in
  process. Prove them against the running store; see Inspecting.
- Screen specifications are TypeScript (`cratis-specifications-test-application-ui` where installed).

## Gates

Run from the application root.

| Phase | Command | Passes when |
| --- | --- | --- |
| Backend and specifications | `./gradlew build` | Compilation, including `ARCKSP` diagnostics, succeeds; tests run and pass |
| Client, if generated | `./gradlew generateArcProxies` (also attached to `build` by the Arc plugin) | Generated commands and queries match the backend |
| Frontend, if present | `yarn lint`, then `yarn build` | No errors |

The proxy task reads the generated Arc artifact manifests. If the frontend imports proxies, run
`./gradlew build` before starting or building it. A run that executed zero specifications is not a
pass. There is no proxy check mode: compare the generated commands and queries with the backend by
name and shape. Use another package manager instead of Yarn when the project does.

## Inspecting

- Running catalog: `/.cratis/commands` and `/.cratis/queries` on the running host. Read them with
  `cratis arc commands list` or `cratis arc queries list`.
- Use `cratis chronicle events get` to verify exact appends; `events tail` returns a high-water
  sequence position, not an event count. `cratis chronicle observers list` and
  `cratis chronicle observers show` show whether a reactor,
  reducer or projection is registered and where it stopped. If an observer is missing, check the
  artifact list first.
- `cratis screenplay conform-namespace` works against the running store for any SDK.

## Not supported in this SDK

- Command operations (an outside call that is reversed when the command fails). Use a reactor that
  executes a follow-up command, with compensating commands.
- Automatic follow-up command from a reactor's return value. Use `ChronicleCommandSideEffectHandler`, as
  shown in Reactions.
- Reactor and read-model scenario harnesses. Use plain unit tests for reducers and reactors, and check
  projections against the running store.
- Routing an observer to another event store by annotation, or through observer-level source
  configuration. Use the `inbox-<source>` event sequence and an explicit subscription.
- The event-model viewer (`/.cratis/event-model`) and `cratis screenplay conform`. Use
  `cratis screenplay conform-namespace` and the specifications as witnesses.
- Publishing a command or query as an MCP tool, which is C# only. Expose it over HTTP instead.

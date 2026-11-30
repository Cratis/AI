# Java: prove a command in Spring MVC

## Contents

- Configure the module
- Bind the handler
- Exercise the actual HTTP contract
- Not supported in this SDK

Choose the JVM Arc SDK when the owning service runs Java. Names below are illustrative.

## Configure the module

Use JDK 17 and a Spring Boot MVC module. The default path is the `io.cratis.arc` Gradle plugin: Arc generates Kotlin adapters for Java models at compile time, and the plugin supplies that Kotlin and KSP tooling and the Arc runtime, so you write no Kotlin. Resolve the plugin from Maven Central in `pluginManagement.repositories`, and use one Arc release for the plugin and the starter.

```kotlin
plugins {
    java
    id("io.cratis.arc") version "<arc-version>"
    id("org.springframework.boot") version "<spring-boot-version>"
    id("io.spring.dependency-management") version "<dependency-management-version>"
}

repositories { mavenCentral() }

cratisArc {
    moduleName.set("TaskApplication")
    endpoints { segmentsToSkip.set(2) }
}

dependencies {
    implementation("io.cratis:arc-spring-boot-starter:<arc-version>")
    implementation("org.springframework.boot:spring-boot-starter-webmvc")
}
```

`cratisArc.endpoints.segmentsToSkip` is the build-time route convention and must equal the runtime `cratis.arc.endpoints.segments-to-skip-for-route`; a disagreement fails startup with an endpoint-options mismatch naming the setting. In `application.properties`:

```properties
cratis.arc.endpoints.segments-to-skip-for-route=2
```

Only when the plugin cannot be used: apply `java`, Kotlin/JVM, KSP and Spring Boot yourself, add `io.cratis:arc`, the starter and `ksp("io.cratis:arc-ksp:<arc-version>")`, and set `ksp { arg("arc.moduleName", "TaskApplication") }`. For broader host wiring use `cratis-arc-host-application`.

## Bind the handler

Put the application class in package `example` and each public type in its own file under `example.tasks`:

```java
@Command
@AllowAnonymous
public record CreateTask(String title) {
    public CompletionStage<TaskCreated> handle(TaskRepository repository) {
        var task = repository.create(title);
        return CompletableFuture.completedFuture(new TaskCreated(task.id(), task.title()));
    }
}

public record TaskCreated(String id, String title) {}

@ReadModel
@AllowAnonymous
public record TaskView(String id, String title) {
    @Path("/api/tasks")
    public static CompletionStage<TaskView[]> all(@FromServices TaskRepository repository) {
        return CompletableFuture.completedFuture(repository.all().toArray(TaskView[]::new));
    }
}

@Repository
public class TaskRepository {
    private final ConcurrentHashMap<String, TaskView> tasks = new ConcurrentHashMap<>();

    public TaskView create(String title) {
        var task = new TaskView(UUID.randomUUID().toString(), title.trim());
        tasks.put(task.id(), task);
        return task;
    }

    public List<TaskView> all() { return List.copyOf(tasks.values()); }
}

public final class CreateTaskValidator implements BlockingCommandValidator<CreateTask> {
    @Override
    public Class<CreateTask> getCommandType() { return CreateTask.class; }

    @Override
    public List<ValidationResult> validate(CreateTask command, CommandContext context) {
        return command.title() == null || command.title().isBlank()
            ? List.of(ValidationResult.error("A task title is required.", List.of("title")))
            : List.of();
    }
}
```

`@Command` and `@ReadModel` come from `io.cratis.arc.artifacts` (with `FromServices`), `@AllowAnonymous` from `io.cratis.arc.authorization`, `@Path` from `io.cratis.arc.queries`, `CommandContext` and `CommandValidator` from `io.cratis.arc.commands`, `ValidationResult` from `io.cratis.arc.results`, and the blocking validator types from `io.cratis.arc.java`.

`title` binds from the request, while the generated adapter resolves the unannotated handler argument from Spring. The adapters await the returned `CompletionStage`. A record component alone does not enforce a rule; register the validator as a bean in the application class:

```java
@Bean
public CommandValidator<CreateTask> createTaskValidator() {
    return new BlockingCommandValidatorAdapter<>(new CreateTaskValidator());
}
```

`@AllowAnonymous` is for this local proof and does not bypass a host security chain; use the service's required identity for a protected command. Start with `SpringApplication.run(TaskApplication.class, args)` via `./gradlew bootRun`. A model mistake surfaces as an `ARCKSP` compiler error.

## Exercise the actual HTTP contract

A conventional route is the `api` prefix, the package segments left after the skip, and the kebab-case command name: with the skip of 2, `example.tasks.CreateTask` is served at `/api/create-task`; with no skip it would be `/api/example/tasks/create-task`. An explicit query `@Path` is used verbatim.

```sh
api=http://localhost:8080/api
curl -sS "$api/create-task" -H 'Content-Type: application/json' -d '{"title":"Check valve"}'
curl -sS "$api/create-task" -H 'Content-Type: application/json' -d '{"title":""}'
curl -sS -X QUERY "$api/tasks" -H 'Content-Type: application/json' -d '{"arguments":{}}'
```

On a fresh host, check that the first POST gives `isSuccess: true` and a `response` with an ID and the submitted title. The second must give `isSuccess: false`, `isValid: false`, and a nonempty `validationResults`. The query's `data` should contain just the first task with the returned ID. This proves validation prevented a write; calling `handle` directly would skip that check. For preflight only, POST the same JSON to the command route suffixed with `/validate` without executing the command.

For a 404, compare the package, the skip in both places and the generated output before changing the request. For a shared client, run the same probes against each real host's mapping; compare method, JSON names, success and rejection, not just the status code.

## Not supported in this SDK

- Inferring a durable append from `isSuccess` or this in-memory query — read the event back from the configured durable event store, or independently read the committed row/document for database-backed state. Use `cratis-chronicle-select-client` for event-store client selection.

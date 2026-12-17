---
applyTo: "**/*.java"
paths:
  - "**/*.java"
audience: public
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Java conventions

Write idiomatic Java for Java callers and follow `.editorconfig`. `cratis-arc-select-backend-sdk` chooses the Arc or Chronicle SDK.

- Keep one public top-level type per file, named for the domain in American English. Name a new interface for its role without an `I` prefix unless the module already uses one, and never rename a published interface such as `IChronicleClient` or `IEventStore`: callers bind to it.
- Use records for immutable values with compact constructors for invariants, and sealed interfaces for closed variants. Make classes final unless designed for extension; compose through constructor injection.
- Reject an invalid null at entry with `Objects.requireNonNull(value, "value")` and annotate meaningful null with `@Nullable`. Annotate nullable record components explicitly: an unannotated reference becomes a non-null Kotlin type. Return `Optional<T>` for ordinary absence, never as a field or parameter.
- Return the `CompletionStage<T>` interface from asynchronous APIs, never a concrete `CompletableFuture`, and never `get`, `join` or block on a request thread. Prefer the caller's executor; own threads only through a named `ExecutorService` with explicit shutdown. Bridge Kotlin `suspend` work as a `CompletionStage` over a scope you own and cancel.
- Use unchecked exceptions and add no checked `throws` to framework-facing interfaces. Throw `IllegalArgumentException` for an invalid argument, report command refusals through validation and use a domain `RuntimeException` only for a refusal callers must distinguish. Log with SLF4J once, where the failure is handled.
- Document public API contracts in Javadoc.
- Run `./gradlew build` and `./gradlew test`, or the repository's Maven gate. Keep `-Xlint:all -Werror` on and fix warnings rather than suppressing them. Test Java-facing contracts from Java in `src/test/java` with JUnit Jupiter, not only from Kotlin.

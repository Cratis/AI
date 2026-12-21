# Java review checklist

Use for Java applications on the JVM Arc and Chronicle SDKs. Consume authorized Gradle compile (including KSP) and test results. Names are illustrative.

## Application architecture

- **Commands:** put a public instance `handle` on the `@Command` class or record. An optional public instance `provide` runs after authorization and validation, before `handle`, not on `/validate`. Verify the prepared value reaches the parameter and is not fetched again. Generated adapters await `CompletionStage` results; a refused command must not look like a completed success.
- **Authorization:** operation-level authorization replaces artifact-level authorization. Check the effective policy on each changed method, including observable delivery and tenant selection.
- **No declaration:** with no authorization annotation, the built-in evaluator still requires a signed-in caller. A public operation needs `@AllowAnonymous`; flag one that is public only by assumption.
- **Refusals:** an exception that implements `ValidationFailure` becomes a validation result for the caller; any other throw is an unexpected-error outcome. Check that expected business refusals use the former.
- **Queries:** use public static methods on `@ReadModel` and `@FromServices` parameters for infrastructure, not caller arguments. Return `QueryPage` for provider-paged data with its authorized total; an array is a result shape, not an automatically paged selection.
- **Live queries:** a `java.util.concurrent.Flow.Publisher` can stream updates but does not supply a current snapshot. Use `ObservableState` when the initial GET needs a current value; verify that a bare publisher's not-ready response is not rendered as an empty result.
- **Generated adapters:** Arc KSP processes Java declarations and generates adapters; change the declaration, not the generated adapter or TypeScript proxy. Check `ARCKSP` diagnostics for command and query signature, transport, routing and response-shape errors, including Java/Kotlin interoperability warnings.

## Code analysis

Use the authorized Arc KSP output to identify what was checked. Errors prevent adapter and manifest generation; warnings still need review on changed code. IDs below use the `ARCKSP` prefix.

- **Setup:** `0001` invalid processor configuration; `0002` unresolved declaration; `9999` an unclassified processor error, not a source-level rule to suppress.
- **Build:** the `io.cratis.arc` Gradle plugin enables KSP and treats compiler warnings as errors. Treat a build that disables either, or suppresses an `ARCKSP` error, as a finding.
- **Command:** `0100` missing command annotation (warning), `0101` unsupported declaration, `0102` invalid handler, `0103` invalid preparation method, `0104` unsupported parameter, `0105` unsupported return, `0106` ambiguous key, `0107` unused prepared value (warning), `0108` contradictory access policy, `0109` ambiguous response, `0110` invalid event routing metadata.
- **Query:** `0200` unsupported read model, `0201` invalid method, `0202` ambiguous overload, `0203` unsupported parameter, `0204` unsupported return, `0205` transport/result mismatch, `0206` ambiguous or duplicate route, `0207` duplicate qualified name, `0208` invalid infrastructure parameter, `0209` unsupported Kotlin default parameter, `0210` invalid host adapter.
- **Contracts:** `0300` unsupported proxy model shape, `0301` invalid Jakarta validation metadata, `0302` ambiguous or unprovable enum wire value, `0303` missing derived type ID, `0304` unsupported derived declaration, `0305` concrete polymorphic base used as a property, `0306` unsupported export target, `0307` unsupported identity details provider, `0308` unsupported fluent validator, `0309` invalid fluent rule, `0310` missing or conflicting fluent metadata, `0311` unsupported or ambiguous ignored validation member.
- **Interop:** `0400` Java/Kotlin interoperability hazard (warning).

## Decision safety

- **Appends:** return a registered `@EventType` fact and ensure the resolved command key is the intended source. Check explicit `EventForEventSourceId` overrides and inherited stream metadata. Facts are appended, not sent back as client responses.
- **Concurrency:** use `EventsWithConcurrencyScopes.builder()` for a nonempty routed batch with explicit scopes. `expectedSequenceNumber(sourceId, sequenceNumber)` takes a Java `long`; use `concurrencyScope` for a narrower scope. Check the expectation came from the decision's read, not from a fresh tail fetched after deciding.
- **Completion:** a successful outermost command commits the staged events for one Chronicle store. Test refusal and absence of persisted events when a nested execution fails, even if the caller ignores its result. A Chronicle commit is not a distributed transaction with Spring Data.
- **Observation:** stable event/observer identities matter for rebuilt views and restarts. An `@OnceOnly` handler still needs duplicate-delivery safety; review failure recovery separately from replay.
- **Registration:** Chronicle has no compile-time analyzer here. A reactor or reducer that fails to start surfaces as `ArtifactRegistrationFailed` and as a line on standard error; `awaitRegistration()` waits for the first attempt, so returning normally does not prove registration succeeded. Look for startup evidence, not only a clean compile.

## Specifications

- **Blocking tests:** configure `CommandScenario` with the generated `ArcArtifactModule`, then use `BlockingCommandScenario` with try-with-resources. For example, assert `shouldHaveValidation("depotId")` for a refused reassignment and no appended fact. If the member is shared, check the reason or constraint detail as well. `shouldBeInvalid()` rejects dependency-only results but cannot distinguish authored rules.
- **Asynchronous tests:** use `AsyncCommandScenario` with `JavaAsyncScope` to exercise CompletionStage-based behavior; verify cancellation or completion and respect the executor's ownership.
- **Not supported in this SDK:** JVM Arc does not accept Reactor `Flux` query results; use JDK `Flow.Publisher` or `ObservableState`. A local scenario does not prove real kernel enforcement or observer catch-up; use a kernel-backed check when that is the claim.

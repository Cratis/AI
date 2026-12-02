# Exercise a C# backend

## Contents

- Setup
- Default path: refuse an invalid command
- Common mistakes
- Command scenario
- Command result assertions
- Appended events
- Seeding before the act
- Slice
- Decision and validator checks without the pipeline
- Authorization check and wiring check
- Query scenario
- Event scenario
- Read-model scenario
- Reactor scenario
- Occurrence scenario
- Graph scenario and graph substitutes
- Running kernel and HTTP host
- Relational storage
- Not supported in this SDK

Names in the examples are illustrative; the application's own domain language replaces them.

## Setup

| Package | Brings |
| --- | --- |
| `Cratis.Arc.Testing` | `CommandScenario<TCommand>`, `QueryScenario<TReadModel>`, `CommandAuthorization`, `CommandWiring`, command-result, decision and validator assertions |
| `Cratis.Arc.Chronicle.Testing` | Event seeding and appended-event assertions on command and query scenarios, `Slice<TCommand>`, `ChronicleCommandWiring`, `DecisionReadAdmissions`; brings the two other testing packages |
| `Cratis.Chronicle.Testing` | `EventScenario`, `ReadModelScenario<TReadModel>`, `ReactorScenario<TReactor>`, `OccurrenceScenario<THandler>`, `GraphScenario`, `ProjectionSlice<TReadModel>`, `ReactionSlice<TReactor>` |
| `Cratis.Testing` | Meta package with the Arc and Chronicle testing packages |
| `Cratis.Arc.Neo4j.Testing`, `Cratis.Arc.Neo4j.Chronicle.Testing` | Graph-session and graph substitutes |
| `Cratis.Chronicle.XUnit.Integration.v3` | Running-kernel fixtures for xUnit |

Write specs with `Cratis.Specifications` and the runner package the repository already uses (for xUnit, `Cratis.Specifications.XUnit.v3`): `Establish`, `Because`, `Destroy` and `should_` facts.

## Default path: refuse an invalid command

Seed another registration so earlier history is distinguishable from this command’s work.

```csharp
using System.Linq;
using System.Threading.Tasks;
using Cratis.Arc.Chronicle.Testing.Commands;
using Cratis.Arc.Commands;
using Cratis.Arc.Testing.Commands;
using Cratis.Arc.Validation;
using Cratis.Specifications;
using Cratis.Arc.Commands.ModelBound;
using Cratis.Chronicle.Events;
using FluentValidation;
using Xunit;

namespace Shipping.Specs.for_RegisterCarrier;

[EventType]
public record CarrierRegistered(string Name);

[Command]
public record RegisterCarrier(EventSourceId Id, string Name)
{
    public CarrierRegistered Handle() => new(Name);
}

public class RegisterCarrierValidator : CommandValidator<RegisterCarrier>
{
    public RegisterCarrierValidator() => RuleFor(c => c.Name).NotEmpty().WithState(_ => "name-required");
}

public class when_submitting_an_empty_name : Specification
{
    readonly CommandScenario<RegisterCarrier> _scenario = new();
    CommandResult _result = null!;

    void Establish() => _scenario.Given.ForEventSource(EventSourceId.New()).Events(new CarrierRegistered("Aster"));
    async Task Because() => _result = await _scenario.Execute(new RegisterCarrier(EventSourceId.New(), ""));
    void Destroy() => _scenario.Dispose();

    [Fact] void should_be_authorized() => _result.ShouldBeAuthorized();
    [Fact] void should_refuse_the_command() => _result.ShouldNotBeSuccessful();
    [Fact] void should_report_the_name_rule() => _result.ValidationResults.ShouldContain(
        rule => rule.Reason == ValidationResultReason.Rule && rule.Members.Contains("name") && rule.State is "name-required");
    [Fact] Task should_not_append_an_event() => _scenario.ShouldNotHaveAppendedEvents();
}
```

The stable `State` distinguishes the required-name rule from other rules on the same member without coupling the spec to the validation message. To prove `should_report_the_name_rule` can fail, remove only the required-name rule: that fact must turn red; then restore it.

For the accepted case, when the handler decides something, assert `_result.ShouldBeSuccessful()` and `await _scenario.ShouldHaveAppendedEvent<RegisterCarrier, CarrierRegistered>(id, e => e.Name == "Aster")`.

Await every assertion that returns `Task`. Chronicle's analyzer reports a Cratis `Should...` assertion whose returned task is discarded as error `CHR0039`: its failure may be carried on a task nobody observes, so the spec could pass regardless of behaviour. Some of these assertions happen to throw before returning; await them all the same. A failed assertion throws its own exception type whose message states what was expected: `CommandResultAssertionException`, `CommandAuthorizationAssertionFailed`, `AppendResultAssertionException`, `EventSequenceAssertionException`, `ReadModelAssertionFailed`, `ReactorSideEffectAssertionException`, `BatchPartitionOutcomeAssertionException` or `OccurrenceScenarioAssertionFailed`. Let it fail the spec, never catch it.

## Common mistakes

- Preserve existing placement and any `#if DEBUG` guards when extending co-located specs; a new case does not need a new project.
- An unauthorized caller never proves a validation rule. Give that case the required role; exercise denial separately.
- Command and query Chronicle givens are synchronous; read-model scenario event givens return a task.

## Command scenario

`CommandScenario<TCommand>` (namespace `Cratis.Arc.Testing.Commands`): `Services`, `Execute(command)`, `Validate(command)`, `LastResult`, `Operations`, `Context`, `WithPrincipal`, `WithClaims`, `Unauthenticated`, `Tenant`, `Clock`, `PinGeneratedValue`, `AllowGeneration`, `GeneratedValues`. Details and false greens: [csharp-command-results.md](csharp-command-results.md).

## Command result assertions

`ShouldBeSuccessful`, `ShouldNotBeSuccessful`, `ShouldBeValid`, `ShouldHaveValidationErrors`, `ShouldHaveValidationErrorFor(message)`, `ShouldHaveValidationErrorBecauseOf(reason)`, `ShouldHaveConstraintViolationFor(name)`, `ShouldBeRejected([reason])` (a concurrency conflict is `ShouldHaveValidationErrorBecauseOf(ValidationResultReason.ConcurrencyViolation)`), `ShouldBeAuthorized`, `ShouldNotBeAuthorized`, `ShouldBeDenied`, `ShouldHaveExceptions`, `ShouldNotHaveExceptions`, and the operation assertions `ShouldHaveExecutedOperation<T>`, `ShouldHaveCompensatedOperation<T>`, `ShouldHaveNoOperationInvocations`. See [csharp-command-results.md](csharp-command-results.md).

## Appended events

Awaited assertions on the scenario: `ShouldHaveAppendedEvent<TCommand, TEvent>(id[, predicate])`, `ShouldHaveAppendedEventsInOrder`, `ShouldHaveAppendedEventsInAnyOrder`, `ShouldNotHaveAppendedEvents([id])`, `ShouldHaveTailSequenceNumber`, `ShouldHaveCompletedStream`. Raw records: `AppendedEvents`, `CompletedStreams`. See [csharp-command-results.md](csharp-command-results.md).

## Seeding before the act

`Given.ForEventSource(id)[.OnRoute(route)].Events(...)` and `.ReadModel(instance)`; `EventRoutes` resolves a route; in an ordinary scenario, `EventScenario.Given` seeds the log that constraints see; routed seeds need decision mode, which commands with decision dependencies use automatically; there `Given` seeds one shared log and `EventScenario` throws. Guarded reads, uniqueness, competing writers (`AppendConcurrently`) and `DecisionReadAdmissions`: [csharp-decision-reads.md](csharp-decision-reads.md).

## Slice

`Slice<TCommand>`: given events, read models and caller, `Run()`, then assertions on `Then`. See [csharp-slice.md](csharp-slice.md).

## Decision and validator checks without the pipeline

`ShouldBeEvent`, `ShouldContainEvent`, `ShouldTarget` on a returned decision; `ShouldBeAccepted`, `ShouldBeRejected` on a `Result<T, ValidationResult>`; `ShouldAccept`, `ShouldReject` on a validator. See [csharp-slice.md](csharp-slice.md).

## Authorization check and wiring check

`CommandAuthorization.For<TCommand>`, `CommandWiring.ShouldBeExecutableIn`, `ChronicleCommandWiring`. See [csharp-command-results.md](csharp-command-results.md).

## Query scenario

`QueryScenario<TReadModel>`: `Perform`, `Observe`, `Given.ForEventSource(id).Events(...)` / `.ReadModel(...)`. See [csharp-query-scenario.md](csharp-query-scenario.md).

## Event scenario

`EventScenario`: `Given`, `When`, append-result and event-log assertions, closing and reopening scopes, redaction (and what needs a kernel: revising, observer replay), `Time`, `Defaults`. See [csharp-events.md](csharp-events.md).

## Read-model scenario

`ReadModelScenario<TReadModel>` (seeding, keyed reads, match assertions, strictness, `Substitutions`) and `ProjectionSlice<TReadModel>`. See [csharp-read-models.md](csharp-read-models.md).

## Reactor scenario

`ReactorScenario<TReactor>` (events, route filters and `OnStream`, read models, history and `Redeliver`, `Page` batches, produced-event assertions) and `ReactionSlice<TReactor>`. See [csharp-reactors.md](csharp-reactors.md).

## Occurrence scenario

`OccurrenceScenario<THandler>` and `OccurrenceContextBuilder`. See [csharp-reactors.md](csharp-reactors.md).

## Graph scenario and graph substitutes

`GraphScenario`, `UseGraphSubstitute`, `UseGraphSessionSubstitute`. See [csharp-graphs.md](csharp-graphs.md).

## Running kernel and HTTP host

Fixtures, artifact overrides, completion and observer waits, collected appends and `HttpClient` helpers. See [csharp-integration.md](csharp-integration.md).

To prove delivery of a projection in a running store: check the append result, await `WaitForCompletion()` on it (namespace `Cratis.Chronicle.Observation`), require `IsSuccess` and no `TimedOut` on what it returns, then query the stored row by the same ID. When a query also filters by caller, check the returned IDs as that caller; the stored row alone cannot prove visibility.

## Relational storage

Specs over an Entity Framework Core context: [csharp-relational.md](csharp-relational.md).

## Not supported in this SDK

- **Query result assertions.** No helpers: assert on the `QueryResult` properties `IsSuccess`, `Data`, `IsAuthorized`, `IsValid`, `ValidationResults`, `IsReady`, `Paging` and `ChangeSet`.
- **Query caller or tenant.** `QueryScenario` has no caller or tenant setter: register an `ICurrentPrincipalAccessor` in `Services` before the first call.
- **Serialization round trip, correlation id, allowed validation severity, exposed exception details.** Prove binding and serialization through the HTTP host.
- **Response assertion.** Assert on the result's `Response` directly.
- **Simulated store refusal.** Seed the real conflicting fact so the in-process constraint refuses the append.
- **Read-model scenario observing another scenario.** Feed events with `ProcessEventsFor`, `CollectEventsFor` or `ProcessAppendedEvents`.

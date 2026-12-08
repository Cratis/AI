# Reserve a seat only while capacity remains

## Contents

- Common mistakes
- Check the capacity rule
- Check which read actually guards the append
- Where does the lookup key come from?
- Which scope guards the append?
- Rule over the raw events of the command's stream
- Failures that mean the command is wired wrong
- Related skills
- Validators outside On

Names are illustrative. Inject the model into the validator for refusals or `Handle` to build the event. Both are protected under `On`.

1. The ASP.NET Core host references the `Cratis` package, which brings Arc with its Chronicle integration (`Cratis.Arc.Chronicle`) and that package's build props; host setup is in `cratis-arc-host-application` (where installed). Put the command and validator together in `Features/Trips/Reservations/`. Use `TripId` as the command's only event-source-ID property: it selects both the trip to read and the trip to append to.
2. Share the source ID and event declarations across commands for the same trip. Request `TripCapacity?` in the validator constructor. For a trip with no events the validator receives `null` or an instance with `Available` 0; the rule refuses both.
3. Leave `CratisReadProtection` unset: the `Cratis.Arc.Chronicle` build props default it to `On`. Without those props do not assume the default. Check with `dotnet msbuild -getProperty:CratisReadProtection`. In deployment, leave `Cratis__Arc__ReadProtection__MaximumMode` unset or set it to `On`; don't lower the maximum when competing writes must be refused.

```csharp
// Features/Trips/Reservations/ReserveSeat.cs
using Cratis.Arc.Commands;
using Cratis.Arc.Commands.ModelBound;
using Cratis.Arc.Queries.ModelBound;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.Projections.ModelBound;
using Cratis.Chronicle.ReadModels;
using FluentValidation;

namespace Dispatch.Features.Trips.Reservations;

public record TripId(string Value) : EventSourceId<string>(Value);
[EventType] public record SeatOffered;

// SeatReserved.cs
[EventType] public record SeatReserved;

// TripCapacity.cs
[Passive, ReadModel]
public record TripCapacity(TripId Id, [Increment<SeatOffered>, Decrement<SeatReserved>] int Available);

[Command]
public record ReserveSeat(TripId TripId)
{
    public SeatReserved Handle() => new();
}

public class ReserveSeatValidator : CommandValidator<ReserveSeat>
{
    public ReserveSeatValidator(TripCapacity? stock) =>
        RuleFor(command => command.TripId)
            .Must(_ => stock is { Available: > 0 })
            .WithMessage("The trip has no seats left.");
}
```

## Common mistakes

- Inject the decision model into the command path; an earlier display read does not guard a later append.
- Treat a concurrency refusal as a stale decision; read and decide again rather than resending the event.
- Treat a passing validate-only call (`{url}/validate`) as form feedback. Under `On` it runs the validators against fresh reads, except for advisory ones; under `Off` or `Measure`, and for advisory reads, a validator can see stored state that lags. Either way nothing is guarded or written, so it does not promise that executing the command commits.

## Check the capacity rule

In the validator spec, validate a `ReserveSeat` against `null`, `new TripCapacity(tripId, 0)` and `new TripCapacity(tripId, 1)`; only the last should pass. This checks the rule, not the guard.

Optional manual check: in a disposable host with one seat left, pause at `Handle()` after validation. Append `SeatReserved` from another process to the same trip and namespace. Confirm that append, then resume. Expect a concurrency refusal and no second reservation.

## Check which read actually guards the append

For a three-reservation limit, give `ReserveSeat` a `RiderId` property. Count `ReservationAdded` and `ReservationCancelled` facts appended **to the rider**, not trip events grouped by a payload property. The validator constructor selects each source separately:

```csharp
public ReserveSeatValidator(
    [LookUpBy(nameof(ReserveSeat.TripId))] TripCapacity? stock,
    [LookUpBy(nameof(ReserveSeat.RiderId))] RiderReservations? reservations)
{
    RuleFor(c => c.TripId).Must(_ => stock is { Available: > 0 })
        .WithMessage("The trip has no seats left.");
    RuleFor(c => c.RiderId).Must(_ => reservations is null || reservations.Active < 3)
        .WithMessage("The rider has reached the reservation limit.");
}
```

Return both events in one `IEnumerable<EventForEventSourceId>` batch: `SeatReserved` to the trip and `ReservationAdded` to the rider. Under `On`, a conflicting change to either guarded source refuses the batch. A lookup does not make a payload-keyed projection protectable.

## Where does the lookup key come from?

- Prefer an injected model: use the command's source key, `[LookUpBy(nameof(Property))]` for another command property, or `[LookUpBy<CallerSubject>]` in `Handle` for the authenticated subject.
- For a key on another protected model in the same member, use `[LookUpBy("order", nameof(OrderSummary.CustomerId))]`. The property must match the target key type; both reads are guarded under `On`.
- For keys injection can't express (such as a service-computed hash, or a key only an application service can supply), compute the key in `Handle` under `On` and await the injected `IDecisionReads`. Use `Get<T>(key)` for a source-scoped model. For a per-stream model, use `Get<T>(eventSourceId, eventStreamType, eventStreamId, eventSourceType)`, always passing the declaration's event source type and stream type for an `[EventStream<TSource>]` model (an omitted or different value is refused with `StreamScopeDoesNotMatchReadModel`); a key-only read of a per-stream model is refused with `ReadModelRequiresStreamScope`. Keep the reader in `Handle`; never move it into `Provide()` to silence `ARCCHR0040`. `ARCCHR0040` is Info only: it has no code fix and changes no runtime behaviour. Suppress it only around that declaration (`#pragma warning disable ARCCHR0040` … `restore`), with a concrete reason and a link to the issue tracking the missing binding; never project-wide. Suppression does not waive concurrency, authorization or acquisition-failure handling.

A null or blank secondary scalar key gives a nullable model parameter `null` without a read or guard. A valid key with no instance still keeps its guard: if no matching event exists yet, the first matching append by someone else refuses this one. For required keys, reject blanks before invocation if you need a field message: acquisition can fail before validator rules run.

## Which scope guards the append?

Prefer the inferred guard. An explicit scope must cover each protected read's source, event types and stream without narrowing them, and expect a position at or before the read's, or expect no matching event. `ExplicitScopeDoesNotCoverReads` means fix or remove the scope. `ReadChanged` means the guard was invalidated, for example by a competing write; read again before resubmitting.

Mark advisory reads `[Unprotected("display only")]` (`Cratis.Arc.Chronicle.ReadModels`). A method annotation covers body reads, not injected parameters (`ARCCHR0034`). If a body read affects a decision, name its independent append guard.

The project property becomes an assembly-level `[ReadProtection(mode)]` (`Cratis.Arc.Commands`). Put `[ReadProtection(ReadProtectionMode.Measure)]` on one command to override the assembly's mode for it; declare the assembly mode through the property, not a second attribute. Lowering a command below `On` removes its guard, so treat it like lowering the project. `Cratis:Arc:ReadProtection:<name>` takes precedence over `ReadProtection:<name>`. `Off` does not guard, `Measure` does not enforce, and a runtime ceiling can lower but never raise the declared mode. Generated metadata is required by default even on JIT. Explicitly setting `RequireGeneratedMetadata` to `false` permits compatibility only where dynamic code is supported.

Outside Arc's command pipeline, [guard the standalone append explicitly](csharp-standalone.md). Check `Admit<T>()` before depending on a finite event-log projection or unfiltered reducer. A join, incompatible key, reducer filter or injected fold dependency can prevent admission. A stream read must cover that stream: use the declared stream type and ID where required, not a key-only read; reducers are not admitted for that path. Enroll a detached token in the unit that commits. Nested helpers must not complete the owner's unit. On refusal, do not degrade to a materialized read.

For a source’s filtered tail, an empty-history check, manual predicates and strategy settings see [Explicit append guards](csharp-scopes.md).

## Rule over the raw events of the command's stream

When the rule reads best over the events of the one stream the Arc command is routed to, and a competing write to that stream must refuse the command, use a stream decision instead of a read model. Declare `public Task<StreamDecision> Provide(IStreamReads reads) => reads.ForCommand();` (`Cratis.Arc.Chronicle.Streams`), take `StreamDecision decision` in `Handle`, inspect it with `decision.Has<TEvent>()` or `decision.EventsOf<TEvent>()`, and return `decision.Append(...)`. That append is guarded by the revision that was read.

- `decision.Append([])` records nothing and guards nothing; it is neither a rejection nor a revision check. Refuse with a `ValidationResult`.
- The command needs a specified event source ID, a declared stream type and a stream ID other than the default; otherwise the read fails with `StreamDecisionRequiresSpecificRoute`.
- Remove `concurrency: true` from the command's routing attributes: the decision's scope replaces automatic capture.

The full pattern, other routes and failures are in the `cratis-arc-declare-command` skill's C# guidance on deciding from event history.

## Failures that mean the command is wired wrong

Tell the two kinds of refusal apart first:

- **A stale or incomplete read** arrives as `ReadChanged` (a guarded read was no longer current at commit: a competing write, or a revision or redaction of the sequence's history) or `ReadIncomplete` (the fold did not reach a consistent position, with or without a competing write; Chronicle attempts it up to three times). Both are a `400` validation result with reason `concurrencyViolation`. `ReadIncomplete` always carries its name as detail; `ReadChanged` carries it only under `On`. Nothing was written and the command is never re-run for you: keep the input, read fresh state and resubmit deliberately.
- **A wiring defect** is every failure in the table below. It is thrown as an exception and, with the default HTTP mapping, surfaces as a server error (`500`) that no retry fixes. An exception response mapping can change the status, not the cause. Change the code; never catch and retry it.

The failures below are code defects, not competing writes. Most are raised under `On`; a row says so where another mode applies.

| Failure | Cause | Fix |
| --- | --- | --- |
| `ReadRefusedWhileReadsAreProtected`, `DetachedReadWhileReadsAreProtected` | The command read state through a path that cannot be guarded | Take the model as a parameter, read through `IDecisionReads` or `DecisionRead<T>` in `Handle`, or mark an advisory read `[Unprotected("why")]` |
| `ImmediateAppendWhileReadsAreProtected` | The command appended directly instead of through its commit | Return the event from `Handle`, or append through `IEventLog.Transactional` |
| `ReadOfSourceWithStagedEvents` | A source was read after events for it were staged; the read cannot see them | Decide once in the outer command and pass the value down |
| `ReadAfterProtectedCommit` | A read ran after an aggregate `Commit()` | Read before committing; return the commit result last |
| `ReadAndAggregateOnSameSource` | A protected read model and an aggregate use the same event source ID label at runtime, even if their stream or source types differ. Under `On`, analyzer `ARCCHR0033` warns earlier, but only when an automatically injected aggregate and read-model parameter statically resolve to the same key; the runtime check is authoritative | Decide from the aggregate's state, or mark a read that does not decide `[Unprotected("why")]`. A protected read of a different event source ID may stay beside the aggregate |
| `DecisionReadConflictsWithConcurrencyScope` | Without enforcement (`Off` or `Measure`), one source has both a decision read and an explicit concurrency scope. Under `On` a scope that covers the read is accepted instead (see "Which scope guards the append?") | Remove the explicit scope, or do not decision-read that source |
| `DeclaredRoutingNotCoveredByExplicitScope` | An explicit scope is narrower than the concurrency the event source declares | Widen the scope or remove the declared concurrency |
| `DecisionReadRequiresUnitOfWork` | A decision read ran with no ambient unit of work | Read inside the command or an owned unit |
| `ProtectedUnitOfWorkRequiresOwner` | Command code called `Commit()`, `Rollback()` or `Dispose()` on the unit of work. Arc owns the command's unit and is the only one allowed to complete it, so that a decision cannot be committed half-guarded | Return the events from `Handle` and let Arc commit; never complete the unit yourself |
| `ReadModelInjectedOutsideDecision` | Under `On`, a read model was resolved through dependency injection anywhere other than `Handle` or a validator constructor, for example in a command filter or a service. A declared per-stream model and a type marked `[Unprotected]` are not refused there | Take the model as a parameter of `Handle` or of the `CommandValidator<T>` constructor and move the rule there. If it is only context, mark the read-model type `[Unprotected("why")]` |
| `ReadModelStreamNotOnCommandRoute` | A per-stream model parameter whose declared source or stream is not the command's route, or the command has no explicit stream ID. Refused in every mode, not only `On` | Route the command to the model's source and stream with an explicit stream ID, or read another stream explicitly through `IDecisionReads` directly in `Handle`, with a reasoned `ARCCHR0040` suppression as described under the lookup keys above |
| `ConcurrentNestedCommandsUnderReadProtection` | A nested command started while another nested command of the same outer command was still running, and one of the commands involved has read protection `On` | Await nested commands one after another |
| `NestedEarlyCompletionUnderReadProtection` | A nested command committed the outer command's unit (an aggregate `Commit()`) | Commit in the outer command |
| `DiscoverableValidatorRefusedInProtectedDecision` | Outside `On`, a `[ProtectedDecision]` command has a discoverable validator without exactly one public parameterless constructor and certified construction is not set up. Under `On`, Arc did not construct the validator for this invocation: it has a scoped, singleton, factory or instance registration | Outside `On`, follow Validators outside On. Under `On`, let convention discovery register the validator as transient |
| `CommandCannotBeBothProtectedAndUnprotected` | `[ProtectedDecision]` and `[Unprotected]` on one command | Keep one |
| `ConflictingReadProtection` | `[ReadProtection]` with `On` or `Measure` and `[Unprotected]` on one command | Keep one |
| `ConflictingContributionsOnLabel`, `ConflictingExplicitScopes` | Two explicit or aggregate guards on one event source contradict each other: the same predicate with two expectations, or a no-check scope mixed with a checked one | Reconcile them into one expectation per predicate, or remove the no-check scope. Guards with distinct predicates may share a source; do not drop an independent guard |
| `ReservedConcurrencyScopeLabel` | A scope label starts with `$read-protection/` | Use another label |
| `ReadProtectionRequiresTheDefaultConcurrencyStrategy` | A custom concurrency strategy is configured and the commit appends an event to a source that a protected read also guards. A protected read of a source the commit does not write to does not trigger it | Use the default strategy for commits that write to a source they read under protection |
| `ReadDependencyTargetMismatch` | A guard belongs to another event store, namespace or event sequence than the unit that commits | Read and write in the same store, namespace and sequence |
| `SourceLessReadNotSupported` | A read with no event source | Read a source-keyed model |

## Related skills

- Validate command input (`cratis-arc-validate-command` skill in `cratis/arc/csharp`)
- Reserve a unique value (`cratis-chronicle-constrain-append`)

## Validators outside On

Prefer `On` with convention-discovered transient validators: there a validator takes a plain read-model parameter and no provider setup is needed.

Outside `On` (`Off` or `Measure`), a `[ProtectedDecision]` command by default runs a discoverable validator only when it has exactly one public parameterless constructor. A validator whose constructor takes anything, including a plain read model, `DecisionRead<T>` or a service, or that has more than one public constructor, is refused with `DiscoverableValidatorRefusedInProtectedDecision`. The plain model is not the cause and swapping it for another dependency does not help; a factory or instance registered for the validator, in the host or in a spec, does not change the refusal either. Choose in this order:

1. Keep the validator input-only (parameterless) and move the state check into `Handle` on a `DecisionRead<T>` parameter.
2. Move the command to `On` and take the plain model in the validator constructor.
3. Only when the validator itself must read state outside `On`, opt into certified construction, described next.

With certified construction the validator takes `DecisionRead<T>` or `IDecisionReads` rather than plain models or raw store readers. This opt-in path requires untrimmed JIT; it does not support trimmed JIT or NativeAOT. After `AddCratisArc`, install `Cratis.Arc.DependencyInjection.ProtectedDecisionServiceProviderFactory` as the host's actual DI factory; pass `ServiceProviderOptions` if you want provider validation because host defaults do not carry over. Execute in a native child scope or let the pipeline open one. An opaque or forwarding provider cannot prove ownership.

Arc constructs a fresh transient graph with one public constructor per type. Scoped or singleton collaborators, factory/instance registrations, keyed, optional and collection dependencies are refused. To configure rules, call `services.AddProtectedDecisionValidator<TValidator>(configure)` instead of supplying an application DI factory; Arc configures the actual fresh instance before it validates. Check the real host's Execute path: a passing advisory validation call alone does not prove acceptance or commitment.

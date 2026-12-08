# Guard an append with a decision in C#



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

# C#: commands that record Chronicle events

## Contents

- Return the event
- Which event source receives the events
- Refuse without recording
- Events for another event source
- Stream routing and completion
- Server-allocated identity
- Subject and tags
- What the audit record keeps

Prerequisite: the `Cratis` package (Arc with its Chronicle integration). Read `references/csharp.md` first; this file adds only what changes when `Handle` returns events.

## Return the event

Return the fact from `Handle`. Arc resolves the event source, enrols the event in the command's transaction and appends it once when the command succeeds. Do not also append it through the event log.

```csharp
using Cratis.Arc.Commands.ModelBound;
using Cratis.Chronicle.Events;

namespace Bank.Accounts.Opening;

public record AccountId(Guid Value) : EventSourceId<Guid>(Value)
{
    public static AccountId New() => new(Guid.NewGuid());
    public static implicit operator AccountId(Guid value) => new(value);
}

[EventType]
public record AccountOpened(OwnerName Owner);

[Command]
public record OpenAccount(AccountId AccountId, OwnerName Owner)
{
    public AccountOpened Handle() => new(Owner);
}
```

- Mark every event with the parameterless `[EventType]`; its ID is then the type name. Pass an explicit string ID only to keep a stored ID stable across a type rename, to resolve a name collision, or to match an ID another system already publishes.
- Type the identity as a concept deriving from `EventSourceId<T>` on the command, not a raw `Guid` or `string`: the typed property is what selects the event source, and a plain `ConceptAs<Guid>` does not.
- The event is the result. Do not wrap it in a separate response record; when the caller also needs a value, return a tuple.

When the command creates the entity and chooses its identity, return the identity beside the event. The ID addresses the event and is the caller's response:

```csharp
[Command]
public record OpenAccount(OwnerName Owner)
{
    public (AccountId, AccountOpened) Handle()
    {
        var accountId = AccountId.New();
        return (accountId, new AccountOpened(Owner));
    }
}
```

| `Handle` returns | What Chronicle does |
| --- | --- |
| An `[EventType]` event | Appended to the command's event source. |
| `IEnumerable<object>` of events | Each appended in order, atomically. |
| `EventForEventSourceId`, or a collection of them | Appended to the ID each value carries. |
| `EventsWithConcurrencyScopes` | Ordered cross-source events with exact, labelled concurrency scopes. |
| Tuple `(event, value)` | The event is appended; the value becomes the response. |
| Tuple containing an `EventSourceId` and an event | The ID selects the event source and becomes the response. |
| Tuple `(event, EventTags)` | The tags attach to every returned event. |
| Tuple `(event, Subject)` | The subject attaches as compliance metadata. |
| `CompleteStream` | Closes a non-default stream after the events commit. |
| `Result<TEvent, ValidationResult>` | The event is appended, or the blocking validation result refuses the command and rolls back the pending events. |

Returned events commit together and roll back together. An immediate event-log append, an explicit early commit and an external service call are outside that boundary.

## Which event source receives the events

1. `ICanProvideEventSourceId.GetEventSourceId()` wins.
2. Otherwise the first public property that is an `EventSourceId`, derives from `EventSourceId<T>`, or carries Chronicle's `[Key]` (`Cratis.Chronicle.Keys`). The typed and attributed forms have equal priority and never form a composite: declare exactly one candidate.
3. With no candidate Arc generates a new identity, which suits creation only.

The default is an identity concept deriving from `EventSourceId<T>`, shared by the command, the events and the read models. A property named `Id` alone selects nothing. Chronicle's `[Key]` selects the event source; `[Key]` from `System.ComponentModel.DataAnnotations` selects only the Arc command key.

When two identities could own the history, name the owner instead of relying on property order:

```csharp
[Command]
public record TransferFunds(AccountId From, AccountId To, Amount Amount) : ICanProvideEventSourceId
{
    public EventSourceId GetEventSourceId() => From;

    public FundsWithdrawn Handle() => new(To, Amount);
}
```

A returned `EventSourceId` addresses the returned events and becomes the response, but it arrives after dependencies were loaded: it never reloads a read model or retargets an aggregate. A returned raw `Guid` is only a response.

## Refuse without recording

A business rule decided in `Handle` returns `Result<TEvent, ValidationResult>` (`Cratis.Monads`, `Cratis.Arc.Validation`): the event, or a failure. Never return a nullable event or an empty collection, since returning no events does not fail the command, and do not move a decision that needs loaded state into a validator class.

```csharp
[Command]
public record WithdrawFunds(AccountId AccountId, Amount Amount)
{
    public Result<FundsWithdrawn, ValidationResult> Handle(AccountBalance balance) =>
        balance.Available >= Amount
            ? new FundsWithdrawn(AccountId, Amount)
            : ValidationResult.Error("The account does not hold that amount.", [nameof(Amount)]);
}
```

Put a rule that should give feedback before submission in a validator instead. Reading state to decide needs the decision guard: `cratis-chronicle-protect-decision` skill.

## Events for another event source

```csharp
public IEnumerable<EventForEventSourceId> Handle() =>
[
    new(From, new FundsWithdrawn(To, Amount)),
    new(To, new FundsDeposited(From, Amount))
];
```

`EventForEventSourceId` is in `Cratis.Chronicle.EventSequences`. Use it only when an event belongs to a different source than the command's own.

## Stream routing and completion

Source identity, stream selection and concurrency are separate decisions. Add stream metadata only when one source needs separate routes.

| Declaration | Effect |
| --- | --- |
| `[EventSource<TSource>]`, optionally with a stream name (`Cratis.Arc.Chronicle.Commands`) | Routes the command through a registered event source definition; the definition supplies the source type, validates the stream and declares the concurrency dimensions. The default when definitions are used. |
| `[EventStreamId("{A}:{B}")]` | Stream ID from a literal or a template over command properties. The default when the ID combines command properties. |
| `ICanProvideEventStreamId` | Stream ID that needs real code beyond joining properties. Combining it with a valued `[EventStreamId]` throws `AmbiguousEventStreamId`. |
| `[EventStreamType("name")]`, `[EventSourceType("name")]` | String metadata for commands that do not use definitions. Do not combine with a contradicting definition. |

### Move a command from string routing to a definition

1. Declare the `IEventSource` with `[EventSource("Name")]` and one `[EventStream("Stream")]` per stream the command used. Use the stored strings as names so existing events and observers still match.
2. Replace `[EventSourceType]` and `[EventStreamType]` on the command with `[EventSource<TSource>("Stream")]`. Keep `[EventStreamId]` or `ICanProvideEventStreamId`: the definition does not supply the stream ID.
3. Review each `concurrency: true` flag. While any flag remains on the command, the flagged dimensions plus the event source ID replace the definition's declared dimensions for that command. Remove the flags to adopt the definition's policy, or keep them deliberately.
4. A string attribute you keep must equal the definition's value. A different value, or a stream name the definition does not declare, fails with `EventRoutingContradictsEventSource` instead of appending.

Analyzer `ARCCHR0013` (Info) points to commands whose source string, and stream string if present, uniquely match a declared definition. It stays silent while the stream is undeclared, so declare the stream first. Review the concurrency flags yourself whichever way you apply the suggestion.

Template parts format strings unchanged, enums by name, `DateOnly` as `yyyy-MM-dd`, `DateTime`, `DateTimeOffset` and `TimeOnly` in round-trip `O` form, `TimeSpan` as `c`, and other formattable values with the invariant culture; concepts format their inner value. `{{` and `}}` escape braces. Arc refuses unknown properties, null or blank parts, malformed braces and a resolved ID that is empty or `Default`. Templates interpolate only on Arc commands; on a Chronicle reactor the same attribute value is literal.

To compute the same ID outside the pipeline (a read endpoint, a seed, a spec), call `EventStreamIdTemplate.ResolveFor(command)` (`Cratis.Arc.Chronicle.Commands`) instead of repeating the join. It resolves the attribute or the provider interface exactly as the pipeline does and returns null when neither declares an ID; `EventStreamIdTemplate.Resolve(template, command)` resolves a given template.

`concurrency: true` on `[EventSourceType]`, `[EventStreamType]` or `[EventStreamId]` adds that dimension to the concurrency scope Arc declares, always together with the target event source ID. On a command routed with `[EventSource<TSource>]`, any such flag replaces the definition's declared dimensions for that command. Without any flag, the default optimistic check still narrows by the routing metadata, and flagging only some attributes can widen the check compared with that default. Neither guards a decision that read state; for that use a stream decision (below) or `cratis-chronicle-protect-decision`.

Per-event routing overrides the command for one event: `new EventForEventSourceId(id, fact) { EventStream = "Archive" }` selects another stream on the command's definition; setting `EventSource = typeof(OtherDefinition)` selects another definition and its own stream. Neither changes the route used to load command dependencies.

With `IEventRoutes` (`Cratis.Arc.Chronicle.Streams`), `routes.For<AccountHistory>("Statement").WithStreamId("2025-03")` derives a route; `route.Route(id, fact)` creates the routed event, and `IStreamReads.Stream(id, route)` or `StreamType(id, route)` guards a decision on that stream or stream type. To decide from the raw events of the stream the command is already routed to, use `IStreamReads.ForCommand()` in `Provide` and take the `StreamDecision` in `Handle`; its `Append` is guarded by the revision used for the check. See [decide from event history](csharp-history.md).

Return `CompleteStream` (for example `route.Complete()`) to stop future writes to a stream; it does not protect a decision from concurrent changes. A default or unset stream ID cannot be completed; the command gets a validation failure. A command with a declared key, a specified ID from `ICanProvideEventSourceId` or an event source ID returned by the handler completes that stream for its source only; a declared event source type narrows it further. Otherwise, including `EventSourceId.Unspecified` and the ID Arc generates for a keyless command, it closes that stream type and ID across every source.

- Arc commits the events first and completes separately, with no expected-tail guard: another writer can append in between.
- If completion fails or the process stops in that window, the events stay committed and the stream stays open. A failed command result is not a rollback: retry completion alone and never append the events again.
- Completing an already completed stream succeeds. Once completed, a later append is refused with a validation failure naming the closed stream.

## Server-allocated identity

`[GeneratedValue]` on an identity parameter (see "Server-generated values" in `references/csharp.md`) works with returned events:

```csharp
[Command]
public record OpenSavingsAccount(OwnerName Owner)
{
    public (AccountId, EventForEventSourceId) Handle([GeneratedValue] AccountId accountId) =>
        (accountId, new EventForEventSourceId(accountId, new AccountOpened(Owner)));
}
```

The generated identity is guarded: the whole event source has to be empty when returned events target it, so a collision refuses the command instead of merging histories. The guard does not cover an immediate event-log append, an external store or an ID the client supplied.

## Subject and tags

Use `ICanProvideSubject.GetSubject()` on the command for a compliance identity known before handling, or return `(fact, new Subject(customerId.ToString()))` when the decision supplies it. The subject need not own the event source.

- `[EventTag("account", nameof(AccountId))]` tags from an input; `[EventTag("origin", Value = "import")]` adds a constant.
- For computed tags implement `ICanProvideEventTags.GetEventTags()` on the command, e.g. `=> [new NamedTag("channel", Channel)]`. For a convention shared across commands implement `ICanProvideCommandEventTags.GetEventTags(object command)` on a discovered service; return an empty sequence when not applicable. `[EventTag]`, `ICanProvideEventTags`, `ICanProvideCommandEventTags` and `EventTags` live in `Cratis.Arc.Chronicle.Commands`; `NamedTag` lives in `Cratis.Chronicle`.
- Arc discovers command tag providers by convention and resolves them from the command's service scope, so they may inject scoped tenant or user services. Keep them transient or scoped; a singleton must not capture request values. They run once per command at the first returned-event append, after authorization and validation, and never for validation-only calls or commands that return no events.
- Every command tag source (attributes, `ICanProvideEventTags`, providers, returned `EventTags`) applies only to events the handler returns. Aggregate-root commits and events appended directly to an event log or sequence get none of them; a direct append must pass its own named tags.
- Return `(fact, new EventTags(new NamedTag("batch", batchId)))` to tag all returned events after handling. Set `NamedTags = [new NamedTag("leg", "credit")]` on an `EventForEventSourceId` to tag only that event. Arc merges by name/value pair at append, not during preflight.
- For explicit guards, return `new EventsWithConcurrencyScopes(events, [new(label, new ConcurrencyScope(expected, EventSourceId: accountId))])`: use the expected revision for the exact history read, and a meaningful nonempty scope label. A label identifies a guard; it does not select the history.

## What the audit record keeps

Arc copies public command values into each event's causation, separately from the event itself. `[NotAudited]` (`Cratis.Arc.Chronicle.Commands`) on a command, property or parameter and Chronicle's `[PII]` on a top-level command property keep the value out. Exclusion is not recursive: mark the containing property or the whole command when nested data is sensitive. Encrypting the event property does not remove the command value from causation. Never store a password or token as a reversible event value.

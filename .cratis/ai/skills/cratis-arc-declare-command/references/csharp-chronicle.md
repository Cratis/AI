# C#: commands that record Chronicle events

## Contents

- Return the event
- Which event source receives the events
- Refuse without recording
- Events for another event source
- Transaction boundary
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
| `IEnumerable<object>` of events | Appended atomically. Order is kept per event source, not across sources ("Events for another event source" below). |
| `EventForEventSourceId`, or a collection of them | Appended atomically to the ID each value carries, in order per event source. |
| `EventsWithConcurrencyScopes` | Ordered cross-source events with exact, labelled concurrency scopes. |
| Tuple `(event, value)` | The event is appended; the value becomes the response. |
| Tuple containing an `EventSourceId` and an event | The ID selects the event source and becomes the response. |
| Tuple `(event, EventTags)` | The tags attach to every returned event. |
| Tuple `(event, Subject)` | The subject attaches as compliance metadata. |
| `CompleteStream` | Closes a non-default stream after the events commit. |
| `Result<TEvent, ValidationResult>` | The event is appended, or the blocking validation result refuses the command and rolls back the pending events. |

Which of these to pick, next to the returns that record nothing, is in "What `Handle` may return" in `references/csharp.md`.

Returned events commit together and roll back together. An immediate event-log append, an explicit early commit and an external service call are outside that boundary; see "Transaction boundary" below.

## Which event source receives the events

1. `ICanProvideEventSourceId.GetEventSourceId()` wins.
2. Otherwise the first public property that is an `EventSourceId`, derives from `EventSourceId<T>`, or carries Chronicle's `[Key]` (`Cratis.Chronicle.Keys`). The typed and attributed forms have equal priority and never form a composite: declare exactly one candidate. On a positional record, Chronicle's `[Key]` may sit on the parameter.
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

An identity created inside `Handle`, such as `new AccountId(Guid.NewGuid())`, is not a generated value and is not guarded: when the source already holds events, the returned events extend that history. When creation must refuse an occupied source, take the identity as a `[GeneratedValue]` parameter ("Server-allocated identity" below).

Queries never use this resolution. A query argument is bound by name, and Chronicle's `[Key]` on it selects nothing: filter by the argument explicitly.

## Refuse without recording

A business rule decided in `Handle` returns `Result<TEvent, ValidationResult>` (`Cratis.Monads`, `Cratis.Arc.Validation`): the event, or a failure. Never return a nullable event or an empty collection, since returning no events does not fail the command, and do not move a decision that needs loaded state into a validator class.

A single `ValidationResult` is the business refusal; give it error severity when the return also carries an operation, where a result below the command's blocking severity does not refuse (an unauthorized `AuthorizationResult` refuses as unauthorized). An error DTO as the other `Result` alternative is response data: the command succeeds, and events already pending in its transaction commit.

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

- **Order.** The values commit atomically, grouped by event source: returned as `A1, B1, A2`, they can commit as `A1, A2, B1`. When the order across sources matters, return `EventsWithConcurrencyScopes`.
- **Occurrence time.** Set `Occurred` on the value to record when a fact happened, for an import or a backfill: `new(AccountId, new FundsDeposited(From, Amount)) { Occurred = creditedAt }`. Left unset, the event carries the append time.

## Transaction boundary

One top-level command is one transaction: Arc starts it before `Handle` runs, enrolls the returned events, and commits or rolls back on the command's result. This holds for a model-bound command over HTTP, one executed through `ICommandPipeline`, one returned by a reactor and one run in a `CommandScenario`. Keep one transaction within one event store, namespace and event sequence. Return events and let Arc commit; that is the default.

| Situation | What happens |
| --- | --- |
| A command executed from inside another command's `Handle` | It joins the outer transaction, and its returned events commit only when the outer command does. An aggregate the nested command commits explicitly is different: it can commit the shared transaction at once, and a later failure of the outer command cannot then undo it. Do not commit an aggregate inside a nested command. Its successful result means "enrolled", not "committed". Inspect the nested result and propagate a failure, or the outer command commits despite it. Not when either command's `Handle` can return an operation: the nested command is then rejected with `InvalidCommandOperation` before it runs. |
| Several commands returned by one reactor | Separate transactions: earlier ones stay committed when a later one fails. Return one command when the events must commit together. |
| A command executed through `ICommandPipeline` from a controller action | Its own transaction, committed when `Execute` returns. A later failure of the action does not undo it. The action's own transactional appends commit when the action ends. `Execute` reports a refusal or failure in the returned `CommandResult` and the action carries on: an unchecked failed result leaves the action successful and its own appends committed. Check `IsSuccess` after every `Execute`. Returning the failed inner `CommandResult` from the action does not fail the action: Arc wraps it as the response data of a successful outer result, and the action's own staged appends still commit. When they must roll back, throw an application exception, with an `IExceptionResponseMapper` giving it the intended status and error code. When the action staged nothing, returning early is enough. |
| A POST controller action as the command | It has a transaction (not with `[AspNetResult]`), but no read protection and no `[GeneratedValue]` parameters. |
| Chronicle's request-level unit-of-work middleware | A different boundary. A command starts its own transaction and never joins it. |

Appending by hand inside `Handle`, when returning the event is not possible:

- `eventLog.Transactional.Append(...)` stages the event in the command's transaction. Awaiting it reports no append outcome, and it throws when no transaction is active.
- A plain `eventLog.Append(...)` persists at once and is never rolled back; a failed one also fails the command when the append went to the command's own event log and belongs to that command. A failed append to another event store, namespace or event sequence is not observed, so check its result yourself. Under read protection `On` it is refused with `ImmediateAppendWhileReadsAreProtected`.
- A read of the event log inside `Handle` sees persisted events only, never the ones still staged.

Anti-pattern: starting work in `Handle` that outlives the command (fire-and-forget, an unawaited continuation). Events it stages after the command completed can be discarded. Await the work, or move it to a reactor.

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

`concurrency: true` on `[EventSourceType]`, `[EventStreamType]` or `[EventStreamId]` adds that dimension to the concurrency scope Arc declares, always together with the target event source ID. On a command routed with `[EventSource<TSource>]`, any such flag replaces the definition's declared dimensions for that command. Without any flag, the default optimistic check still narrows by the routing metadata, and flagging only some attributes can widen the check compared with that default. Without read protection `On`, Arc captures a flagged scope after `Handle` returns, while it processes the response; the unflagged default is captured at commit for an event written through an event source definition. When a returned event's own routing replaces the command's definition with string routing, Arc captures that event's default scope while it processes the response as well. Under read protection `On`, Arc only stages the declared dimensions with the events, and Chronicle resolves the scope at commit. Neither reflects what the handler read, so neither guards a decision that read state; for that use a stream decision (below) or `cratis-chronicle-protect-decision`.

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

- A command property typed `Subject`, or one marked `[Subject]` (`Cratis.Chronicle`, converted with `ToString()`), also declares the subject without code. A typed and a marked property have equal priority, so declare exactly one; `ICanProvideSubject` wins over both.
- A returned `Subject` overrides the command's subject for the returned events only. It arrives after validators, `Provide` and the `Handle` dependencies were resolved, so set the subject on the command when they need it.
- Aggregate `Apply` does not forward the command's subject, declared or returned. Events applied by an aggregate take their subject from the event's own subject metadata, falling back to the event source ID.

- `[EventTag("account", nameof(AccountId))]` tags from an input; `[EventTag("origin", Value = "import")]` adds a constant. Give each attribute a property name or `Value`, never both and never neither (`AmbiguousEventTagValue`). A property that does not exist or is not public and readable fails with `UnknownEventTagProperty`, a null value with `EventTagValueMissing`; an empty string is a valid tag value. A concept contributes the value it wraps.
- For computed tags implement `ICanProvideEventTags.GetEventTags()` on the command, e.g. `=> [new NamedTag("channel", Channel)]`. For a convention shared across commands implement `ICanProvideCommandEventTags.GetEventTags(object command)` on a discovered service; return an empty sequence when not applicable. `[EventTag]`, `ICanProvideEventTags`, `ICanProvideCommandEventTags` and `EventTags` live in `Cratis.Arc.Chronicle.Commands`; `NamedTag` lives in `Cratis.Chronicle`.
- Arc discovers command tag providers by convention and resolves them from the command's service scope, so they may inject scoped tenant or user services. Keep them transient or scoped; a singleton must not capture request values. They run once per command at the first returned-event append, after authorization and validation, and never for validation-only calls or commands that return no events.
- Every command tag source (attributes, `ICanProvideEventTags`, providers, returned `EventTags`) applies only to events the handler returns. Aggregate-root commits and events appended directly to an event log or sequence get none of them; a direct append must pass its own named tags.
- Return `(fact, new EventTags(new NamedTag("batch", batchId)))` to tag all returned events after handling. Set `NamedTags = [new NamedTag("leg", "credit")]` on an `EventForEventSourceId` to tag only that event. Arc merges by name/value pair at append, not during preflight.
- In pipeline extension code, `commandContext.GetEventTags()` reads only the tags the handler returned; `commandContext.ResolveEventTags()` resolves the combined set. A replacement event sequence or unit of work has to support named tags: one that does not fails the tagged append instead of dropping the tags.
- For explicit guards, return `new EventsWithConcurrencyScopes(events, [new(label, new ConcurrencyScope(expected, EventSourceId: accountId))])`: use the expected revision for the exact history read, and a meaningful nonempty scope label. A label identifies a guard; it does not select the history.

## What the audit record keeps

Arc copies public command values into causation, separately from the event itself: `commandType`, `commandTypeFullName`, then every readable public command property under its camel-cased name. This applies to an event the command returns, which also gets `eventSequenceId`, and to any other event appended while the command runs, which does not. An indexer is skipped, and so is a property whose name collides with one of those reserved names. A concept records the value it wraps, numbers and dates are written culture-invariantly, a nested object or collection becomes compact JSON, a null is omitted, and a long value keeps its first 1024 characters followed by `…`.

`[NotAudited]` (`Cratis.Arc.Chronicle.Commands`) and Chronicle's `[PII]` keep a value out. Either may sit on the property, on the positional parameter, on the property's type (a shared concept is then excluded from every command that uses it) or on the command. `[NotAudited]` on the command excludes all of its values; `[PII]` on the command covers only the properties that command type declares, so a property inherited from a base type is still recorded unless it, its type or its declaring type is marked. Exclusion is not recursive: a marking on a member of a nested object does not remove it from that JSON, so mark the containing property, its type, or the whole command with `[NotAudited]`, when nested data is sensitive. Encrypting the event property does not remove the command value from causation. Never store a password or token as a reversible event value.

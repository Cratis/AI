# C#: declare a model-bound Arc command

## Contents

- The default: a command with `Handle`
- What `Handle` may return
- Dependencies and `Provide`
- Current state as a parameter
- Server-generated values
- Route, discovery and transport
- Input binding
- Command context
- Consume a returned value on the server
- Policy gates and pipeline extensions
- Common mistakes
- Analyzers
- Not supported in this SDK

Prerequisite: the `Cratis.Arc` package (or `Cratis`, which adds the Chronicle integration). `[Command]` and `[ProtocolOnly]` are in `Cratis.Arc.Commands.ModelBound`: write `using Cratis.Arc.Commands.ModelBound;` in every command file unless the project references the `Cratis` package, which supplies it as a global using. Names in the examples are illustrative. In an ASP.NET Core host call `builder.AddCratisArc()` before `builder.Build()` and `app.UseCratisArc()` before `app.Run()`. For Arc with Chronicle use `builder.AddCratis()` and `app.UseCratis()` instead.

## The default: a command with `Handle`

A command is a record marked `[Command]` with one public instance `Handle()` method. Arc discovers it, exposes it over HTTP POST, and runs it through the command pipeline. Put it in the slice that owns the change.

```csharp
using System;
using Cratis.Concepts;
using Cratis.Arc.Commands.ModelBound;

namespace Shop.Carts.AddingItems;

[Command]
public record AddItemToCart([property: System.ComponentModel.DataAnnotations.Key] CartId CartId, Sku Sku, Quantity Quantity)
{
    public CartLineId Handle(ICartService carts) => carts.AddItem(CartId, Sku, Quantity);
}

public record CartId(Guid Value) : ConceptAs<Guid>(Value);
public record CartLineId(Guid Value) : ConceptAs<Guid>(Value);
public record Sku(string Value) : ConceptAs<string>(Value);
public record Quantity(int Value) : ConceptAs<int>(Value);
public interface ICartService { CartLineId AddItem(CartId cart, Sku sku, Quantity quantity); }
```

- The record's properties are the request body; use concepts (`ConceptAs<T>`) rather than primitives. Arc serializes a concept as its underlying value.
- `Handle` is a public instance method on the command itself. There is no separate handler class: a public instance `Handle` on a type without `[Command]` that takes a `[Command]` type as a parameter is an analyzer error (static classes and types named `*Extensions`, `*Helper` or `*Helpers` are skipped), and a static or non-public `Handle` on the command does not count.
- Coming from a request and handler pair, merge them: the request becomes the command record, the handler body becomes `Handle`, constructor dependencies become `Handle` parameters, and pipeline behaviours become command filters. Do not keep a handler class that `Handle` forwards to.
- `Handle` may be synchronous or return `Task`, `Task<T>` or `ValueTask<T>`. Follow the collaborator's actual signature: call a synchronous method synchronously, and `await` only what returns a task. Do not invent an asynchronous overload or a `CancellationToken` parameter the collaborator does not declare.
- Parameters of `Handle` are resolved from the command's service scope; register the services in the host as usual.
- One command type has exactly one handler; a second fails startup with `MultipleCommandHandlersForSameCommandType`.

Decide where each part of the work goes before writing `Handle`:

| Need | Put it in |
| --- | --- |
| Look up data the decision depends on | `Provide()`, received as a `Handle` parameter |
| Refuse because of that data | `Result<T, ValidationResult>` from `Provide` or `Handle` |
| The one change the command is named for | `Handle`, through the owning service or a returned event |
| A further side effect (audit entry, notification, external call) | A returned `ICommandOperation`, in a tuple beside the response |

To record events instead of calling a service, read [Chronicle commands](csharp-chronicle.md). To decide from the raw events of a stream or through an aggregate root, read [decide from event history](csharp-history.md). To expose a command from an MVC controller, read [controller commands](csharp-controller.md).

## What `Handle` may return

Pick the return type from what the caller and the system need:

| The command must | `Handle` returns |
| --- | --- |
| Change state through a service; the caller needs nothing back | `void` or `Task` |
| Give the caller one value | `T`: the identity or a value the decision produced |
| Record a fact (Chronicle) | The event, or a collection of events |
| Record a fact and give the caller a value | A tuple `(event, value)` |
| Either succeed or refuse | `Result<TSuccess, ValidationResult>`, or `ValidationResult` alone when success carries nothing |
| Refuse as unauthorized from data the decision loaded | `Result<TSuccess, AuthorizationResult>` |
| Perform a further side effect | A tuple with an `ICommandOperation`, or `CommandOperations` for several |

To refuse a command, return a single `ValidationResult` for a business rule, or an `AuthorizationResult` that is not authorized. Give the `ValidationResult` error severity whenever the return also carries an operation: there a result below the command's blocking severity does not refuse. A response value handler can fail the command too: a failed aggregate commit result does, and so can a custom handler. An error DTO, a nullable event, an empty collection of events and a collection of `ValidationResult` do not refuse: the command succeeds.

The pipeline classifies the returned value. Values it consumes on the server never reach the caller.

| `Handle` returns | What the pipeline does |
| --- | --- |
| `void`, `Task` | No response. |
| `T`, `Task<T>`, `ValueTask<T>` | A value no handler consumes becomes `CommandResult<T>.Response`. |
| One `ValidationResult` (`Cratis.Arc.Validation`) | On an ordinary return, makes the result invalid, even at warning or information severity. When the return also carries an operation, Arc applies the command's validation severity threshold instead: a result below the blocking severity (a warning, by default) is dropped, the command succeeds and the operation runs. Use error severity for a refusal. |
| `ValidationResult[]`, `IEnumerable<ValidationResult>` | Not a refusal: no built-in handler consumes a collection, so it becomes the response and the command succeeds. In a tuple it counts as the unconsumed value, and a second one is a declaration fault. When the return also carries an operation, the collection is left out of the response and still does not refuse. Return one `ValidationResult`, or put the rules in a validator. |
| `AuthorizationResult` (`Cratis.Arc.Authorization`) | Not authorized: the command is refused as unauthorized. Authorized: consumed, and the command succeeds. Use it only when the verdict depends on data the decision loaded; otherwise declare the policy on the command. |
| `ICommandOperation` | Executed on the server after `Handle`; never the response (`cratis-arc-declare-operation` skill where installed). |
| `CommandOperations` | An explicit ordered batch of operations, possibly empty. |
| An event, a collection of events, `EventForEventSourceId` | Appended by the Chronicle integration (see [Chronicle commands](csharp-chronicle.md)). |
| `Result<TSuccess, TError>` (`Cratis.Monads`), a `OneOf` wrapper | The active alternative is processed by these same rules. Nested wrappers work. |
| A tuple | Every non-null element is classified on its own; at most one unconsumed element becomes the response. |

```csharp
[Command]
public record ApplyDiscountCode(CartId CartId, DiscountCode Code)
{
    public Result<DiscountApplied, ValidationResult> Handle(IDiscounts discounts) =>
        discounts.Find(Code) is { } discount
            ? new DiscountApplied(CartId, discount.Percentage)
            : ValidationResult.Error("The discount code is not valid.", [nameof(Code)]);
}
```

A further side effect is returned, not performed in `Handle`. Pair the response with an operation in a tuple; Arc sends the first to the caller and executes the second in the pipeline:

```csharp
public record RecordCartEmptied(CartId CartId) : ICommandOperation
{
    public void Execute(IAuditTrail audit) => audit.CartEmptied(CartId);
}

[Command]
public record EmptyCart(CartId CartId)
{
    public (CartEmptied, RecordCartEmptied) Handle() =>
        (new CartEmptied(CartId), new RecordCartEmptied(CartId));
}
```

`ICommandOperation` is in `Cratis.Arc.Commands`; `Execute` takes its services as parameters and follows their signatures (`cratis-arc-declare-operation` skill where installed). Use a response value handler instead only when many commands return the same server-consumed type (see "Consume a returned value on the server").

- A single `ValidationResult` on the ordinary response path refuses the command; beside an operation only one at a blocking severity does. An error-named record in a `Result` is plain response data and leaves the command successful.
- With a compiler supporting native unions, `public readonly union DiscountOutcome(DiscountApplied, ValidationResult);` can be the declared return type. Only the active case is processed; declare nameable closed alternatives so the generator can emit metadata and the typed accessor. This does not enable union request binding or native-union `Provide`.
- Return `new CommandOperations([reserveStock, notifyWarehouse])` for two ordered `ICommandOperation` values, not a bare array. With operations present, validation collections are control values rather than response candidates.
- Two unconsumed tuple elements produce an exception-bearing result (`MultipleUnhandledTupleValues`), not a two-field response: return one record.
- A `null` return supplies no response. Never return `null` or an empty collection to signal a refusal.
- A result that is not successful never carries a response: Arc clears it. Do not design an error payload as the response type; report the failure as a `ValidationResult`.
- Do not return the read model the command affects. A returned read-model instance is plain response data: nothing refreshes it or keeps it in step with what queries serve. Return the identity or a value the decision produced, and let the caller query or observe the view.
- `ValidationResult.Information(...)`, `.Warning(...)` and `.Error(...)` take a message and optional member names.

## Dependencies and `Provide`

Add `Provide()` when the decision needs data fetched first: `Provide` loads, `Handle` decides from what it is given. Prefer it to loading inside `Handle` or a validator whenever loaded state drives the decision, so `Handle` can be exercised with plain values. `Provide` runs after authorization, validation and filters pass, and before `Handle`; it never runs for a validate-only request. Its return value is matched to `Handle` parameters by type.

```csharp
[Command]
public record ApplyShippingRate(CartId CartId, PostalCode Destination)
{
    public Result<ShippingRate, ValidationResult> Provide(IShippingRates rates) =>
        rates.Find(Destination) is { } rate
            ? rate
            : ValidationResult.Error("We do not ship to that destination.", [nameof(Destination)]);

    public ShippingRateApplied Handle(ShippingRate rate) => new(CartId, rate.Amount);
}
```

When nothing can be missing, return the value directly (`public ShippingRate Provide(IShippingRates rates) => rates.For(Destination);`). `Provide` is synchronous or asynchronous to match the lookup it calls: return `Task<T>` and take a `CancellationToken` only when that lookup is itself asynchronous.

| `Provide` returns | Effect |
| --- | --- |
| A value, `Task<T>`, `ValueTask<T>` | Passed to the `Handle` parameter of that type. |
| A tuple | Each element feeds the parameter of its type. |
| `ValidationResult.Error(...)`, typically through `Result<T, ValidationResult>` | The command is refused as invalid; `Handle` does not run. |
| An `AuthorizationResult` that is not authorized | The command is refused as unauthorized. |
| `IEnumerable<ValidationResult>` or a `CommandResult` | Merged as control feedback, not a handler argument. Unauthorized, exception or blocking validation feedback stops execution; nonblocking feedback is dropped. |
| Throws | The result carries the exception. |

- `CancellationToken` is supplied by Arc in both methods, never from dependency injection: the request-aborted token over HTTP, or the token the in-process caller passed.
- `Provide` prepares input; it is not a response and not a place for writes. Keep the write in `Handle`, in a returned operation or in a returned event.
- A provided value that no `Handle` parameter consumes is a mistake.
- Each provided value is consumed once: a parameter takes the first unconsumed value its type is assignable from. Arc binds parameters in declaration order, except that the Chronicle integration binds a parameter another one depends on first (the source of a `[LookUpBy]`, for example). Two parameters of one type therefore bind by binding order and by the order the values were provided. Give each provided value its own record or concept type so order never decides.
- A `Handle` parameter is filled in this order: a `[GeneratedValue]` capture, the cancellation token, a provided value, then a parameter resolver or the service container. A provided value never fills a `[GeneratedValue]` parameter or the cancellation token. A provided value that matches a caller-keyed read-model parameter (`[LookUpBy<TKeyProvider>]`) is always refused with `InvalidLookUpBy`. When the command declares a sibling lookup, the source parameter of that lookup and every parameter carrying `[LookUpBy]` are acquired by the resolver even when a provided value fits. Without a sibling lookup, a matching provided value fills a parameter with a property-based `[LookUpBy]` and the lookup does not run, so do not provide a value of a type you also look up.
- For a value many commands need, register a scoped service and take it as a parameter instead of repeating `Provide`.

## Current state as a parameter

A read model whose storage integration can load it by key may be a parameter of the validator constructor, `Provide` or `Handle`; Arc loads it once per command by the command key and shares the instance.

```csharp
using System.ComponentModel.DataAnnotations;

[Command]
public record ChangeQuantity([property: Key] CartLineId Id, Quantity Quantity)
{
    public Task Handle(CartLine line, ICartLines lines) => lines.Replace(line with { Quantity = Quantity });
}
```

- **Command key.** Mark one property with `[Key]` from `System.ComponentModel.DataAnnotations`, or implement `ICanProvideKeyForCommand.GetKey()` for a computed key. A property named `Id` alone is not a key. Only the first `[Key]` property is used. An event-sourced command selects its event source differently (see [Chronicle commands](csharp-chronicle.md)).
- **Absence.** A nullable parameter receives `null` for a valid key with no record. A non-nullable parameter makes the state required: a missing record refuses the command as invalid before the code runs. Under Chronicle read protection `On`, a nullable parameter also receives `null` (when neither the parameter nor its read model type is marked `[Unprotected]`), with no read and no guard, when its key comes from a command property that is not an event-source candidate (an `EventSourceId`, a type deriving from `EventSourceId<T>`, or a property carrying Chronicle's `[Key]`) and that value is null, empty or whitespace-only: treat that `null` as "no key supplied" as well as "not found", or reject blank values before invocation. A parameter or read model type marked `[Unprotected]` gets no such shortcut. A malformed non-blank key is still refused. With Chronicle, a public settable non-nullable concept property of the command that arrives `null` is refused as required ("The value is required.") during command validation. Only the first event-source candidate property is exempt, even when `ICanProvideEventSourceId` supplies the event source ID; get-only properties are not checked.
- **Another key.** `[LookUpBy(nameof(MoveLine.TargetCartId))]` on the parameter (`Cratis.Arc.Commands`) loads that model by the named command property instead of the command key. For state owned by the caller rather than named in the request, use `[LookUpBy<CallerSubject>]` (the caller's `sub` claim). Caller-derived lookups (`[LookUpBy<TKeyProvider>]`) are supported only on a Chronicle read model that is not per-stream. Elsewhere, including Entity Framework Core and MongoDB state, Arc refuses the lookup with `InvalidLookUpBy` when it resolves that parameter; a parameter Arc binds itself, such as `CancellationToken`, silently ignores the attribute. For another claim derive from the abstract `CallerClaim`, e.g. `public sealed class CallerTenant() : CallerClaim("tenant_id");`, and use `[LookUpBy<CallerTenant>]`: the key is the single distinct nonempty value of that exact claim type; an anonymous or system caller, or no value, counts as missing, and several distinct values as ambiguous. For any other source implement `IReadModelKeyProvider` whose `Resolve(ReadModelKeyContext)` returns `ReadModelKeyLookup.Found(key)`, `Missing` or `Ambiguous`. A provider sees only the caller and the target read-model type. Arc shares one instance, so it needs a public parameterless constructor and must be stateless and thread-safe, with no services, dependency injection or IO; if the key needs those, a provider does not fit, so have sign-in issue the key as a claim instead. Never invent a client-supplied property for it. A missing or ambiguous key or a throwing provider refuses the command as unauthorized (`ReadModelKeyResolutionDenied`: `IsAuthorized` false, HTTP 403) before `Handle` runs, never as a validation failure. Arc never falls back to a client key, even for a nullable parameter; the absence rules above apply only once a key is found.
- To contribute an integration-wide key convention, implement `ICanResolveKeyForCommand.Resolve(object command)`, e.g. `command is MoveLine move ? move.LineId.ToString() : null`. Custom resolvers precede the default; first nonempty key wins.
- Under effective Chronicle read protection `On`, `[LookUpBy(nameof(line), nameof(CartLine.CartId))] Cart cart` takes its key from the sibling protected `CartLine line` parameter. Arc reads the source parameter first, whatever the declaration order. When the target is read, both reads guard the command's append. A nullable target is `null`, with no target read and no guard for it, when a nullable source is absent or the source's relationship value is null, empty or whitespace-only. A non-nullable source with no record refuses the command before the target is bound, whatever the target's nullability. The relationship property's type must exactly match the target model's key type (a nullable wrapper is allowed). A cycle, an unknown sibling name, an `[Unprotected]` or per-stream model, or an effective `Off` or `Measure` mode is refused with `InvalidLookUpBy` before Arc acquires arguments for that member. A sibling lookup always needs the Arc source generator's metadata for the relationship property and the target key type, even when `ReadProtection:RequireGeneratedMetadata` is `false`; without it the lookup is refused with `InvalidLookUpBy`. Use `[ProtectedDecision]` on a command that requires guarded decision reads; mark an advisory parameter `[Unprotected("display only")]` only if it cannot affect the decision.
- Which store loads the parameter is decided by the integration that owns the read model type (Chronicle, Entity Framework Core, MongoDB); nothing is registered per command. Only when writing an integration for another store, implement `ICanResolveReadModelForCommand` (`ReadModelTypes`, `Ownership`, `Resolve(Type readModelType, CommandContext commandContext)` returning `null` when nothing exists for the key) and register it with `services.AddReadModelsForCommand(resolver)`. `ReadModelForCommandOwnership.Declared` claims its types even when another provider resolves them; `Fallback` claims only types nothing else resolves.
- Never return `null` or a nullable event to express "the record is missing": check the nullable parameter and return a `ValidationResult` failure instead.
- Sharing the instance is not a lock or a freshness guarantee. Protect a rule that must hold under concurrent writes with a storage constraint, a conditional write, or the Chronicle decision guard (`cratis-chronicle-protect-decision` skill).

Failures when the state cannot be loaded. A refused caller-derived key (`[LookUpBy<TKeyProvider>]`) is not one of them: it is the authorization failure above, and application exception mappers do not change it. By default, of the table rows, the first two are client-input failures (HTTP 400, reason `ValidationResultReason.DependencyUnavailable`, a generic message that does not name the read model type), and the rest are defects in the application and surface as server errors. During command execution an `ICommandExceptionMapper` (`Cratis.Arc.Commands`) can replace these outcomes; a validation-only call does not consult it, and an `IExceptionResponseMapper` does not replace the built-in validation failures.

| Failure | Cause | Fix |
| --- | --- | --- |
| `ReadModelDoesNotExistForCommand` | Non-nullable read-model parameter; the key resolved but no record exists. | Intended when the record is required. Make the parameter nullable when absence is valid. |
| `UnableToResolveReadModelFromCommandContext` | The command carries no usable key. | Declare the command key (or the event source identity for a Chronicle command). |
| `CannotResolveCommandDependency` | A non-nullable `Handle` or `Provide` parameter that is not a registered read model resolved to nothing. | Register the service, or make the parameter nullable. |
| `CannotResolveValidatorDependency` | The same for a validator constructor parameter. | Register the service, or make the parameter nullable. |
| `AmbiguousReadModelLookup` | Chronicle read model: several command properties have the model's key type. | Select one with `[LookUpBy(nameof(...))]`. |
| `InvalidLookUpBy` | `[LookUpBy]` names a missing property, sits on a non-read-model parameter, combines the property and provider forms, puts a caller-derived lookup on a resolved parameter other than a non-per-stream Chronicle read model, or `Provide` supplies a value for a caller-keyed parameter. | Use exactly one lookup form on a read-model parameter and let Arc load it. |
| `CommandReadModelKeysMissing` | Chronicle read model: the generated key metadata for the command or read model is absent while generated metadata is required. That is the default, and always the case where dynamic code is unavailable. | Enable the Arc source generator in the project that declares the type. Setting `ReadProtection:RequireGeneratedMetadata` to `false` instead falls back to reflection with a warning, only on a runtime that supports dynamic code; sibling lookups (`[LookUpBy(nameof(line), …)]`) get no fallback. |
| `ReadCannotBeProtected` | Chronicle read protection `On`: the parameter's read model has a shape the decision guard cannot cover (a reducer with constructor dependencies or an event filter, joins or children, a key taken from an event property, a key whose read-model schema is neither a string without a format nor a `Guid` with format `guid` or `uuid` (the CLR type alone does not decide this), another event sequence, pinned generation delivery), or the parameter is an `IMongoCollection<T>` of a Chronicle read model. | Apply the fix the message names for that parameter: inject the read model itself, or read a source-keyed model without those features. Mark the parameter `[Unprotected("why")]` only if it cannot affect the decision. Under `Measure` or `On`, analyzer `ARCCHR0024` warns for the refused shapes visible in source; `ARCCHR0026` reports the `IMongoCollection<T>` parameter (a warning under `On`). |
| `ProtectedReadModelKeyAccessorMissing` | Chronicle read protection: a key is a custom record or class (not a scalar, concept or tuple) that the source generator could not describe, for example a partial or external type. | Before the host starts, call `ProtectedReadModelKeyAccessors.Register<WarehouseKey>(new(nameof(WarehouseKey.Warehouse), key => key.Warehouse), new(nameof(WarehouseKey.Section), key => key.Section))` (`Cratis.Arc.Chronicle.ReadModels`) with every public readable instance property, once per concrete type. Prefer a concept or scalar key. |

A spec that only asserts "the command was refused" also passes on `DependencyUnavailable`, where no rule ran. Assert the specific rule failure.

To catch an unregistered `Handle` or validator-constructor dependency for every command before anything invokes it, add a command wiring check over the command assembly (`cratis-specifications-exercise-backend` skill). It needs no host and runs no command.

## Server-generated values

Let the server allocate a value only when the application, not the caller, owns it. The value type declares how it is made by implementing `IGeneratable<TSelf>` (`Cratis.Concepts`) with a static `New()`; the command asks for it as a `Handle` parameter.

```csharp
public record CartId(Guid Value) : ConceptAs<Guid>(Value), IGeneratable<CartId>
{
    public static CartId New() => new(Guid.NewGuid());
}

[Command]
public record OpenCart(CustomerId Customer)
{
    public CartId Handle([GeneratedValue] CartId cartId, ICartService carts)
    {
        carts.Open(cartId, Customer);
        return cartId;
    }
}
```

- The value is a parameter, not a command property, so it is absent from the request body and from the generated proxy.
- Implement `IGeneratableInContext<TSelf>` (`New(GenerationContext context)`) when the strategy needs the command's received time or tenant; Arc then always calls the context form.
- The capture name defaults to the parameter name. Pass a name (`[GeneratedValue("cart")]`) only when scenarios must survive a parameter rename; names are case-sensitive and unique per command.
- Arc generates after `Provide` allows the command to continue, then validates the value against its concept rules. Any failing rule, at any severity, is a server fault (`GeneratedValueRejected`), not a caller refusal. Never log the rejected value.
- `CommandContext.GeneratedValues.Get<CartId>("cartId")` reads a capture.
- With the Chronicle integration a generated identity is guarded: the event source must be empty when events are appended to it. Use `[GeneratedValue(Freshness = GeneratedValueFreshness.Unguarded)]` only for a destination that is meant to exist already.
- Generation does not make a command idempotent. Keep caller-selected references as command properties.

## Route, discovery and transport

The route is derived from the namespace and type name under the `api` prefix. `ArcOptions.GeneratedApis` changes the convention for the whole host: `RoutePrefix` (default `api`), `SegmentsToSkipForRoute` (default zero), and `IncludeCommandNameInRoute` (default true). For example, `builder.AddCratisArc(options => options.GeneratedApis.RoutePrefix = "service")` changes the prefix for generated routes.

| Attribute | Effect |
| --- | --- |
| `[Path("/api/carts/open")]` (`Cratis.Arc.Queries.ModelBound`) | Literal route for this command and its `/validate` sibling. Not prefixed, not inherited, no route templates, no trailing `/`. Use only when the derived route is wrong. |
| `[ExcludeFromDiscovery]` (`Cratis.Arc`) | Hides the command from the command catalog and OpenAPI. The endpoint stays callable; it is not a security boundary. Inherited. |
| `[ProtocolOnly]` | No HTTP execute or validate route, no catalog entry, no generated proxy. The command still runs through the full pipeline in-process and from protocol adapters. Not inherited, not an authorization bypass. |
| `[EndpointGroup("name")]` (`Cratis.Arc`) | Places the command in a named endpoint group configured on the host. |

```csharp
[Command]
[ProtocolOnly]
public record ExpireAbandonedCarts(DateTimeOffset OlderThan)
{
    public Task Handle(ICartService carts) => carts.Expire(OlderThan);
}
```

## Input binding

- Express presence separately from nullability: `required string Reason { get; init; }` requires the JSON property; use a validator to reject blank text. A positional `string? Note = null` models an optional note. For MCP schema descriptions use `[property: System.ComponentModel.Description("Customer-facing delivery note")]` on a record parameter.
- A body Arc cannot construct the command from is refused as a validation result with reason `malformedRequest`, after the authorization checks that need no command instance. A denied caller still gets the authorization refusal.
  - `members` holds the failing JSON path, camelCased per segment with array indices kept: `$.notBefore` becomes `notBefore`, `$.Items[2].When` becomes `items[2].when`. A root failure or a failure without a path has no member.
  - The message is the fixed text "The request body could not be read or is not valid for this command."; parser details, converter messages and type names are never echoed. An `[ExplicitOffset]` refusal names the member instead: "DateTime command property 'notBefore' requires an explicit offset or Z."
  - Clients branch on `reason` and `members`, not on the message text.
- `[property: ExplicitOffset]` (`Cratis.Arc.Commands`) on a `DateTimeOffset`, `DateTime`, their nullable forms, or a concept wrapping them requires the wire value to carry an offset or `Z`. `DateOnly` is not supported.
  - Accepted: uppercase `T`, hours and minutes, optional seconds with up to seven fractional digits, then a `+hh:mm` or `-hh:mm` offset or uppercase `Z`, such as `2026-10-16T12:30+02:00` or `2026-10-16T10:30:00.5Z`. Refused: date-only text, a missing offset, lowercase `t` or `z`, more than seven fractional digits.
  - A `DateTimeOffset` keeps the supplied offset and tick precision. A `DateTime` is converted to UTC with `Kind == Utc`. A concept follows the type it wraps and serializes as a plain date-time string.
  - It adds no ordering rule; compare dates in a validator.

```csharp
[Command]
public record ScheduleDelivery(CartId CartId, [property: ExplicitOffset] DateTimeOffset NotBefore)
{
    public Task Handle(IDeliveries deliveries) => deliveries.Schedule(CartId, NotBefore);
}
```

## Command context

`CommandContext` describes one execution. Filters, response value handlers and execution scopes receive it as an argument; elsewhere inject `ICommandContextAccessor` and read `Current` (it throws outside an execution).

| Member | Meaning |
| --- | --- |
| `CorrelationId` | Identifies the execution; also on the result. |
| `Type`, `Command` | The command type and instance. |
| `ReceivedAt` | When the command was received. Use it instead of reading the clock. |
| `AuthorizedPrincipal` | Set only when scheme authentication selected an authenticated principal that differs from the original caller; otherwise `null`, even when a scheme selected an equivalent principal. Read the caller from `ICurrentPrincipalAccessor.Current` (`Cratis.Arc.Authorization`), not from this. |
| `Dependencies` | Resolved `Provide` values and handler arguments; empty during filters. |
| `Values` | Case-insensitive extension values, shared across the execution. |
| `GeneratedValues` | Captures of `[GeneratedValue]` parameters. |
| `ProvidedValues`, `ValuesAs<T>()` | Values supplied by the application's context value providers shared with queries and availability; `ValuesAs<T>()` reads them as a typed record. Distinct from `Values`. |
| `SliceLocation` | The slice the command belongs to, resolved from its namespace. |
| `AllowedSeverity` | The caller's requested severity threshold, if any. |
| `Response` | The selected response; available only after `Handle`. |
| `ServiceProvider`, `CancellationToken` | The command's scope and token. |

`context.GetResolvedKey()` returns the command key Arc resolved for state lookup. It is `null` or empty when the command carries no usable key (Chronicle supplies an empty string for an unspecified event source ID), so check with `string.IsNullOrEmpty`. Use it in a filter or execution scope that needs the command's target.

Contribute values with `ICommandContextValuesProvider`; it is discovered automatically.

```csharp
public class ChannelValuesProvider(ISalesChannel channel) : ICommandContextValuesProvider
{
    public CommandContextValues Provide(object command) => new()
    {
        ["Shop.SalesChannel"] = channel.Current
    };
}
```

Providers run for execution and for validate-only requests, before authorization filters: keep them cheap, repeatable and free of writes, and prefix keys the application owns. Context values are application data, not trusted identity; read identity from `ICurrentPrincipalAccessor`.

## Consume a returned value on the server

Prefer a command operation for work a command triggers. Implement a response value handler only for an integration that must interpret a returned type for every command.

```csharp
public record StockAdjustment(Sku Sku, int Delta);

public class StockAdjustmentHandler(IStock stock) :
    ICommandResponseValueHandler,
    ICommandResponseValueHandler<StockAdjustment>
{
    public bool CanHandle(CommandContext context, object value) => value is StockAdjustment;

    public async Task<CommandResult> Handle(CommandContext context, object value)
    {
        var adjustment = (StockAdjustment)value;
        await stock.Adjust(adjustment.Sku, adjustment.Delta, context.CancellationToken);
        return CommandResult.Success(context.CorrelationId);
    }
}
```

- Implement both interfaces. The non-generic one does the work; the generic marker tells the proxy generator that the type is consumed on the server and is not the response.
- Every handler whose `CanHandle` matches runs, and their results are merged. Keep `CanHandle` free of side effects; it may run more than once.
- For values identified by an attribute rather than a type, declare `ICommandResponseValueHandlerForAttributed<TAttribute>` or `ICommandResponseValueHandlerForAttributedEnumerable<TAttribute>` instead of the typed marker.
- Handlers are discovered; they apply to model-bound commands only. Arc does not compensate work a handler performed.

## Policy gates and pipeline extensions

- Put `[Authorize(Policy = "ManageCarts")]` from `Cratis.Arc.Authorization` on the model-bound command, or `[AllowAnonymous]` for a deliberately public command. Use `cratis-arc-authorize-request` (where installed) for the policy. Do not substitute availability for authorization.
- With typed availability configured (`services.AddArcAvailability()`), `[Available<CartManagement>]` requires a block, `[AvailableFor<Staff>]` an audience, and `[AvailableWhen<WarehouseOpen>]` a condition. Separate attributes must all pass.
- Validation normally blocks errors. `[BlockOnValidationSeverity(ValidationResultSeverity.Warning)]` on the command or the assembly makes warnings block too. `[TreatWarningsAsErrors]` applies to controller actions only and has no effect on a model-bound command. `[AllowCallerValidationSeverity(ValidationResultSeverity.Warning)]` opts the command into caller-selected strictness up to that limit. These govern validation and a `ValidationResult` returned beside an operation, not a `ValidationResult` returned on its own by `Handle`.
- For infrastructure-supplied parameters implement a parameter resolver (`Cratis.Arc.DependencyInjection`); it is discovered, so no registration is needed. The first resolver that owns a parameter wins; if none owns it, the container resolves the type. A null for a non-nullable parameter fails as an unresolvable dependency whether a resolver or the container supplied it; a nullable one receives null.
  - Synchronous lookup: implement `ICanResolveParameterDependency.TryResolve(IServiceProvider services, ParameterInfo parameter, out object? dependency)`; return `true` for parameters you own and `false` for the rest.
  - Asynchronous lookup: implement `IAsyncParameterDependencyResolver` and `ValueTask<ParameterDependencyResolution> Resolve(IServiceProvider, ParameterInfo)`. Await the lookup and return `ParameterDependencyResolution.Resolved(value)` for every parameter you own (also when the value is null), `NotResolved` otherwise. `Handle()` and `Provide()` binding awaits `Resolve`. The interface extends `ICanResolveParameterDependency`, and consumers that cannot await, such as validator constructors, still call `TryResolve`. Keep the same ownership rule there: return `true` for owned parameters (with a synchronously obtained value, or null) and `false` only for parameters you do not own.
- Use `IAvailabilityCommandFilter` for availability, `IAuthorizationCommandFilter` for access, `ICommandFilter` for ordinary pre-execution checks. For example, an access filter's `Task<CommandResult> OnExecution(CommandContext context)` can return `Task.FromResult(allowed ? CommandResult.Success(context.CorrelationId) : CommandResult.Unauthorized(context.CorrelationId))` using its computed verdict. An exception result isn't an authorization denial.
- Filters run in three groups: availability, then authorization, then the ordinary filters, which include validation. Execution stops at the first blocking result. Over HTTP a failed command answers with the first status that applies: 403 not authorized, 400 not valid (including a malformed body, or a required read model with no record for a usable key), 503 retryable, otherwise 500 (including a required dependency that resolved to nothing for any other reason); an exception response mapping can replace the status.
- To bracket execution (ambient state, commit on success, release resources) implement an execution scope (`Cratis.Arc.Commands`); `cratis-arc-invoke-command` (where installed) covers the lifecycle.
- To turn a known exception type escaping any command into a different failure, such as a validation finding, implement `ICommandExceptionMapper` (`Cratis.Arc.Commands`); `cratis-arc-invoke-command` (where installed) covers the contract. `IExceptionResponseMapper` only sets an HTTP status, an error code and optional headers (such as a retry delay) and cannot produce member findings.

## Common mistakes

- Putting a service in the command payload instead of injecting it into `Handle`.
- Adding a second `Handle` overload instead of choosing one handler.

## Analyzers

`ARC0002` warns about a command-shaped type without `[Command]`, `ARC0003` reports a public instance `Handle` that takes a `[Command]` type as a parameter on a type without `[Command]` (static classes and types named `*Extensions`, `*Helper` or `*Helpers` are skipped), and `ARC0004` reports a command without a public instance `Handle`. `ARC0005` flags a `Provide` value that `Handle` does not consume. `ARC0006` flags a non-nullable read-model dependency so that "required" is a deliberate choice. Generated-value diagnostics are in `cratis-fundamentals-name-value` (where installed); the full list is in `cratis-code-review` (where installed).

## Not supported in this SDK

- No separate handler class for a model-bound command: the handler is the command's own `Handle`.
- No multi-command batch API: nothing submits several commands as one atomic unit. Declare one command for the whole decision and return all its events and operations. With Chronicle, a command executed inside another command's `Handle` shares the outer transaction (see [Chronicle commands](csharp-chronicle.md)); that is nesting, not a batch.
- No schema-first descriptor alternative to a model-bound command: declare the input and response as CLR types, or retain MVC binding for an existing controller API.

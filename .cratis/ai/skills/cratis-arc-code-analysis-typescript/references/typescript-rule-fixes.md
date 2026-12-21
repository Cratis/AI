# Fix `arc-core` findings

## Contents

- Binding and discovery rules
- Command, query and authorization rules
- Chronicle rules
- .NET IDs without a TypeScript rule

Each rule is named `arc-core/<rule>`. "Reports" is the exact shape the rule recognizes; "Misses" is what it cannot see, so a clean run is not proof there. No rule offers an automatic fix. Class and event names are illustrative.

## Binding and discovery rules

- **`missing-field`.** Reports: a non-static property on a `@command()` or `@readModel()` class without `@field`, when it is public or `protected`. Skips `private` and `#private` members, names starting with `_`, and `declare` properties. Fix: add `@field(Type)` if the property is wire data, because the wire schema omits unmarked properties; make it `private` or `#` if it is internal state. A `declare` property is never emitted, so it cannot carry wire data either.
- **`declared-field`.** Reports: `@field` on a `declare` property (other decorators are not checked). Fix: drop `declare` and use a definite assignment, `@field(String) note!: string;`.
- **`inject-binding`.** Reports: `@inject(...)` on `handle` whose token count differs from the parameters before the first default or rest parameter, or (with type information) a class token whose instance type cannot be the parameter's type. Misses: opaque tokens, `@inject` on `provide`. Arc binds tokens by position. When the command defines `provide()` and the token list has no `provided(Type)`, exactly one extra **leading** `handle` parameter receives the value `provide()` returned. Parameters from the first default or rest parameter on are not counted. Fix: put the prepared value first, then one token per remaining parameter in order:

  ```typescript
  @command()
  export class AssignShift {
      @field(ShiftId) shiftId!: ShiftId;
      provide() { return new Roster(); }

      @inject(Scheduler)
      handle(roster: Roster, scheduler: Scheduler) { /* … */ }
  }
  ```

  To bind the prepared value at another position, list `provided(Roster)` at that position instead.
- **`query-binding`.** Reports: on a `@query(...)` with explicit descriptors (`argument(...)`, `service(...)`, `queryOptions()`; a leading options object is not counted), a descriptor count that differs from the parameters before the first default or rest parameter, or (with type information) an `argument` or `service` token that cannot produce its parameter. Skips bare `@query()`, which uses inferred metadata. Fix: one descriptor per bound parameter, in order. Do not add a descriptor for a parameter with a default value: that fails this rule and startup. For an optional wire argument, use `argument('limit', Number, { optional: true })` on a parameter without a default and handle the missing value in the body.
- **`query-argument-name`** (opt-in). Reports: a string-literal `argument('wireName', …)` whose name differs from the parameter at the same position. Arc never uses the local name. Fix: rename the local parameter; renaming the wire argument changes the query string every caller and generated proxy sends.
- **`misplaced-decorator`.** Reports: `@query` not on a static method of a `@readModel()` class; `@inject` not on an instance `handle` or `provide` of a `@command()` class; method-level `@authorize`, `@roles` or `@allowAnonymous` not on a static `@query` method of a `@readModel()` class; any of these on a property. Fix: move the decorator to its supported site. Command authorization goes on the command class.
- **`unexported-artifact`.** Reports: a `@command()`, `@readModel()` or `@validator()` class that is not exported. An inline `export` and an `export { AssignShift }` list in the same file both count. Fix: export it; discovery registers only exported declarations.
- **`validator-target`.** Reports: a class extending `CommandValidator`, `QueryValidator`, `ConceptValidator` or `ModelValidator` without `@validator(Target)`. Fix: add `@validator(AssignShift)`. Use the `generatedMetadata` option (Options in the language reference) only when generated metadata is installed and checked in CI.

## Command, query and authorization rules

- **`arc0002`.** Reports: an undecorated, non-abstract class with a public (not `private` or `protected`) instance property and a non-static, non-private `handle()`. Skips names ending in `Helper` or `Extensions`; with type information, a handler taking a command is left to `arc0003`. Fix: if it is a command, add `@command()` and `@field` on its wire properties. If it is a service, make its state `private` or `protected`.
- **`arc0003`** (type information only). Reports: an undecorated class whose instance `handle()` takes a `@command()` class as its first parameter. Arc runs only `handle()` on the command instance. Fix: move the logic into the command's own `handle()` and inject collaborators with `@inject`.
- **`arc0004`.** Reports: a `@command()` with no instance `handle()`, own or inherited. A `static handle` does not count; TypeScript `private` and `protected` handlers do. Fix: add an instance `handle()`.
- **`arc0005`.** Reports: `provide()` directly returning a value while `handle()` declares no parameters and none is inherited. Returning `undefined`, `void …`, `rejected(...)` or `denied(...)` is exempt; returns nested in conditions or blocks are not checked. Fix: add a leading `handle` parameter for the value, or stop returning it.
- **`arc0010`.** Reports: an `async handle()` on a `@command()` with no `await`, no `for await`, and no `return` of a non-literal value directly in its body; awaits inside nested callbacks do not count, and returning a literal or `undefined` does not count as asynchronous. Fix: remove `async` only when no caller depends on the returned promise and turning a rejected promise into a synchronous throw is acceptable. Otherwise await the real asynchronous work, or keep `async` and suppress the line with that reason.
- **`arc0012`.** Reports: `throw new Error(...)` or another built-in error (`TypeError`, `RangeError`, `ReferenceError`, `SyntaxError`, `URIError`, `EvalError`, `AggregateError`, with or without `new`) written inside a `@command()`, `@validator()` or `@readModel()` class. Misses: throws in helpers and through aliases. Fix: throw a domain-named error class (`class ShiftAlreadyAssigned extends Error {}`); for invalid input, reject it in a validator instead of throwing.
- **`arc0014`.** Reports: a `@query()` method declaring its own type parameters, such as `static all<T>()`. Fix: use concrete parameter and return types.
- **`arc0015`** (type information only). Reports: in a `@query` method of a `@readModel()` class, `new SomeConcept(parameter)` where `parameter` is a primitive-typed method parameter. The pipeline validates the declared argument, not a concept built later. Fix: declare the argument as the concept, `@query(argument('shiftId', ShiftId))` with `static byShift(shiftId: ShiftId)`. Review optional and search arguments before changing their declared type.
- **`arc0019`.** Reports: `@allowAnonymous()` together with `@authorize()` or `@roles()` on the same class or the same method. A class restriction overridden by a method-level `@allowAnonymous()` is not reported. Fix: decide the intended access and keep only that. If the operation must be protected, remove `@allowAnonymous()`; remove the restriction only when the operation is deliberately public.

## Chronicle rules

- **`arcchr0003`.** Reports: in a `@reactor()` class, a direct `this.<field>.eventLog.append(...)` or `appendMany(...)` (also `.transactional`) when that field is initialized from, or assigned earlier in the same method from, `getEventStore(...)` or `getStore(...)` called on `this.client` or `this.runtime`. Misses: stores from other clients, uninitialized fields, helpers and callbacks; it cannot prove the store belongs to the reactor. Fix: return the event (or several) from the handler so Chronicle appends it.
- **`arcchr0006`** (type-checked preset only). Reports: a reactor handler that returns a `@command()` instance (directly, through a top-level promise, one level of array, or a `this.helper()` in the same reactor) when neither the handler nor the reactor is `@onceOnly()` and the reactor has no replay handler for that event. Misses: handlers whose name is not the camel-cased event class name or whose first parameter is not typed as that `@eventType()` class, classes from compiled packages, `any`/`unknown` returns, and commands executed through the server instead of returned. It does not judge whether repeating the command is safe. Fix by deciding what replay does with the effect:
  - The effect must not repeat on replay (a notification, a payment request): mark the handler, or the whole reactor, `@onceOnly()`.
  - Replay must rebuild or adjust the effect: add a replay handler for the **same** event, a method named `replay` plus the event class name or one marked `@replay(ShiftAssigned)`. It replaces the live handler during replay, even if it returns nothing.

  In both cases keep the command safe to run twice: once-only does not stop redelivery after failed-partition recovery.

  ```typescript
  import { onceOnly, reactor } from '@cratis/chronicle/reactors';

  @reactor()
  export class ShiftNotifications {
      @onceOnly()
      shiftAssigned(event: ShiftAssigned): NotifyWorker {
          return new NotifyWorker(event.workerId);
      }
  }
  ```

- **`arcchr0007`.** Reports: in a `@command()`'s `handle()` or `provide()`, a direct `eventLog.append(...)` or `appendMany(...)` (also `.transactional`) on a store held in a `this` field, on a store from `getStore(...)` called on a `this` field, or on a store from an injected `ChronicleReadModels` parameter, through a local variable or inline. Misses: helpers, callbacks and stores from anywhere else. Fix: return the event (or a tuple of events and a response) from `handle()` so it joins the command's append batch. To target another event source, return `eventForEventSourceId({ eventSourceId, event })`.
- **`arcchr0009`.** Runs only when `@cratis/arc.chronicle` resolves from the linted file. Reports: a field or constructor parameter property of a `@command()` whose camel-case words (or adjacent pairs) include Passphrase, PrivateKey, AccessKey, Pin, Otp, Cvv, Cvc, SecurityCode or AuthorizationHeader, unless the field is marked `@notAudited()` or `@pii()`, the command class is marked `@pii()` (which withholds all its values), or the field is annotated `number`, `boolean`, `Date`, `Guid`, `DateOnly`, `TimeOnly` or `TimeSpan`. Names containing password, secret, token, credential or apiKey (any case) are withheld from causation at runtime and are never reported; do not mark them. Private fields are checked too. Misses: computed and inherited fields, and types hidden behind aliases. At runtime every other own string, number, boolean, Guid, date or time value of the command, and every concept wrapping one, is written to the causation of every event it appends. Fix: mark an operational secret (a passphrase, one-time code, key) `@notAudited()` from `@cratis/arc.chronicle`; mark personal data about a person `@pii()` from `@cratis/chronicle/compliance` instead (`cratis-chronicle-protect-personal-data`). Then review the remaining fields: a secret whose name the heuristic misses is recorded unless marked.
- **`arcchr0010`** (type-checked preset only). Reports: a `@command()` with no own `@key()` field, `getKey()` or `getEventSourceId()` whose `handle()` returns `tuple(guid, new SomeEvent())`, where `guid` is a Fundamentals `Guid` (`Guid.create()`, `Guid.parse(...)` or a variable) and the event is a direct `new` of an `@eventType()` class. The Guid is only a response; the event goes to a new random event source on every execution. Misses: commands that extend another class, string ids, event factories, returns inside loops, `switch` or `try`, and events from compiled packages. Fix, when the id should identify the event source:
  - return `tuple(eventSourceIdResponse(id.toString()), new ShiftOpened())`, which appends the event to `id`, overriding any key, and returns `id` to the caller; or
  - give the command a key: a `@key()` field, `getKey()`, or `getEventSourceId()` (which takes precedence), so every event it returns goes to that event source.

  Keep the plain Guid response when it is not meant to route the event.

## .NET IDs without a TypeScript rule

- **ARC0001:** queries may return any shape.
- **ARC0006:** `commandReadModel(Type)` already rejects a missing model unless `{ optional: true }` is passed.
- **ARC0007–ARC0009:** TypeScript has classes, not records; concepts are classes extending `ConceptAs`.
- **ARC0011:** roles are strings; there is no `nameof`.
- **ARC0013:** validation selectors are captured, never invoked on input, and unwrap concepts automatically.
- **ARC0016–ARC0018:** operations are returned `CommandOperation` objects, not annotated methods.
- **ARC0020–ARC0021:** The Node host has no ASP.NET Core attributes. Register named handlers in `authenticationSchemes` and select them with `@authorize({ schemes })`.
- **ARCCHR0001:** there is no aggregate `On` method-signature convention to check.
- **ARCCHR0002:** a second `@key()` on one command throws when the class is defined.
- **ARCCHR0004:** an explicit event type id equal to the class name is not redundant here: it keeps the persisted identity stable across minification or renaming.
- **ARCCHR0005:** `commandReadModel(Type)` without an owner fails at startup, but an event returned from a command on a host without `withChronicle` becomes an ordinary response and nothing reports it; check the host wiring.
- **ARCCHR0008:** there are no data-annotation keys.

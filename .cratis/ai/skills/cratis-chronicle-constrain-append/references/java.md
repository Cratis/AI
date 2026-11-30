# Constrain an append from Java

Use the Chronicle JVM client. Declare a single-field claim on the event record itself; use a dedicated `IConstraint` when the key is composite, case-insensitive or scoped. Names below are illustrative.

## Reserve a value

```java
import io.cratis.chronicle.constraints.*;
import io.cratis.chronicle.events.EventType;

@EventType
record CodeAssigned(@Unique(id = "pickup-code", message = "Pickup code already assigned.") String code) {}

@EventType @RemoveConstraint("pickup-code")
record LockerEmptied() {}
```

Annotate the record component (or the field of a plain class); the locker ID is the event source, not a component of the key. Appending `LockerEmptied` for a locker releases that locker's claim. Include both records in store discovery. Then prove the cycle in a disposable namespace: assign a code to one locker, expect the same code to be rejected for a second, empty the first, and expect the second assignment to succeed.

Give a component of another event type the same `id` (e.g. `record CodeChanged(@Unique(id = "pickup-code") String replacement)`) to make it a claimant of the same rule. Annotate just one component per event type per name; a second one fails registration with `EventTypeAlreadyAddedToUniqueConstraint`. Without `id` the rule takes the component's name; without `message` the kernel message stands, and the first message declared for a name is used. The component may be a `ConceptAs<String>` value type. Model-bound property rules are case-sensitive and unscoped, and a source replacing its value frees its previous claim.

## Composite, case-insensitive or scoped keys

Move the rule to a dedicated definition **instead of** the component annotation when the model cannot express it. This form has no remover: claims are released only when the owner replaces its value.

```java
import io.cratis.chronicle.constraints.*;
import io.cratis.chronicle.events.EventType;
import io.cratis.chronicle.java.UniqueConstraintBuilderJavaBridge;

@EventType record CodeAssigned(String code) {}
@EventType record CodeChanged(String replacement) {}

@Constraint(id = "pickup-code")
class PickupCode implements IConstraint {
    @Override public void define(IConstraintBuilder builder) {
        builder.unique(u -> {
            UniqueConstraintBuilderJavaBridge.on(u, CodeAssigned.class, "code");
            UniqueConstraintBuilderJavaBridge.on(u, CodeChanged.class, "replacement");
            u.ignoreCasing().withMessage("Pickup code already assigned.");
        });
    }
}
```

Each `on` maps a claiming event into the **same** key. For a composite, pass the names in tuple order, e.g. `on(u, CodeAssignedAtDepot.class, "depot", "code")` on the same bridge. Map every other claimant in the same order. Use real event property names, at least one per type, no duplicates; add each event type just once per rule. By default comparison is case-sensitive, and a source replacing its value frees its previous claim. Omit `ignoreCasing()` unless case is insignificant.

By default there are no extra scope dimensions. Before `unique` or `uniqueFor`, call `builder.perEventSourceType()` to separate source types, `builder.perEventStreamType()` to separate stream types, or `builder.perEventStreamId()` to separate stream instances. Chain calls to combine dimensions; they affect subsequently added entries. Give separate rules separate definition classes and stable IDs: the fallback name is the definition class's simple name. Templates in `withMessage` may contain `{key}` for a returned detail key; the client substitutes detail values locally.

## Limit an event to one occurrence per source

For a recurring lifecycle use model-bound **class** annotations, with both event classes included in store discovery:

```java
@EventType @Unique(id = "pickup-ready", message = "Pickup already ready.")
record PickupReady() {}

@EventType @RemoveConstraint("pickup-code") @RemoveConstraint("pickup-ready")
record LockerEmptied() {}
```

Without `id`, class-level `@Unique` uses the event class's simple name. Without a custom message the kernel message stands. `@RemoveConstraint` is repeatable, so one event releases several model-bound rules, as here. For a dedicated occurrence rule (e.g. to add scope), use `builder.uniqueFor(PickupReady.class, "Pickup already ready.")`, or `builder.uniqueFor(PickupReady.class)` without a custom message, **instead of** the class annotation. This dedicated form has no remover.

## Register and check the outcome

Store artifact discovery registers event types, model-bound declarations and `@Constraint` classes on connect; ensure the scanned packages include the remover. Append through the blocking store and branch on the result:

```java
// store is the BlockingEventStore from BlockingChronicleClient.getEventStore(...)
var result = store.getEventLog().append(lockerId, new CodeAssigned(code));
if (!result.isSuccess()) {
    for (var violation : result.getConstraintViolations()) {
        if ("pickup-code".equals(violation.getConstraintId())) {
            // Map this rejection to the domain conflict; do not log raw getDetails() values.
        }
    }
    // Also handle other constraint IDs, getConcurrencyViolation() and getErrors().
}
```

Only when this process registers dedicated rules by hand (discovery turned off), unwrap the coroutine store and register schemas first, then the constraint instance, before accepting writes:

```java
IEventStore raw = store.unwrap(); // io.cratis.chronicle.IEventStore
EventTypesServiceJavaBridge.register(raw.getEventTypes(), CodeAssigned.class, CodeChanged.class);
ConstraintsServiceJavaBridge.register(raw.getConstraints(), new PickupCode());
```

With discovery turned off there is no Java bridge for model-bound declarations: call `store.registerAll()` instead.

An instance without both `IConstraint` and `@Constraint`, or a definition referencing a class without `@EventType`, can be skipped. Prove registration by appending the same value from two distinct source IDs. Check the rejected result's constraint ID, not its message. `getSequenceNumberValue()` reads the append position, not a per-violation position. For `store.getEventLog().appendMany(lockerId, events)`, inspect each returned result.

## Not supported in this SDK

- A remover for a dedicated `IConstraint` rule: `@RemoveConstraint` binds only to model-bound rules of that name. Keep a releasable rule model-bound, or register it from a capable owning service.
- Several remover types for one rule: only the first discovered remover is emitted. Model one common release event instead. Per-value retention and tuple-specific release require an owning SDK that can register them.
- Merged mutually exclusive occurrence types: each entry emits one type. Model one event with an outcome field instead of reusing a constraint name.
- Sequence filters (including event-log-only), closing/reopening scopes, shared closers and payload-derived stream IDs: register these rules through a capable owner, not a pre-append read in Java.
- Custom message callbacks: use a static template or render the violation in application code. No public constraint registry query: use discovery and verify with a collision test.
- Typed per-violation kind, event type, position and retry hints: use `getConstraintId()`, `getMessage()` and `getDetails()` for known conflicts. Keep other failures distinct; do not classify an unavailable index or retry an ambiguous write by parsing text.

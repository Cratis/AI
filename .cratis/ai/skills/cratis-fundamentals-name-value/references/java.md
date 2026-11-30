# Generating values in Java

## Contents

- Setup
- Make a concept generate its own value
- Generators
- Patterns and check digits
- Generation context
- Generate in a command handler
- Guard a new event source
- Specs
- Secrets and causation
- Not supported in this SDK

Names such as `OrderId`, `TicketNumber` and `OpenOrder` are illustrative. Declaring a concept record itself is taught by `cratis-fundamentals-concept`.

## Setup

| Need | Artifact | Package |
| --- | --- | --- |
| `GenerateValue`, `Generatable<T>`, `GeneratableInContext<T>`, `GenerationContext`, `Checksum`, `ValueEncoding`, `ConceptAs<T>` | `io.cratis:fundamentals` | `io.cratis.fundamentals.concepts` |
| `@Command` | `io.cratis:arc` | `io.cratis.arc.artifacts` |
| `EventForEventSourceId`; `@EventType`; `ConcurrencyScopeBuilder` | `io.cratis:cratis` (or `io.cratis:arc-chronicle-spring-boot-starter`) | `io.cratis.chronicle.eventSequences`; `io.cratis.chronicle.events`; `io.cratis.chronicle.eventSequences.concurrency` |
| `EventsWithConcurrencyScopes`, `ChronicleCommandScenario`, `ChronicleCommandScenarios` | same | `io.cratis.arc.chronicle` |
| `CommandScenario`; `BlockingCommandScenario` | `io.cratis:arc-testing` | `io.cratis.arc.testing`; `io.cratis.arc.testing.java` |

An Arc application already has `io.cratis:fundamentals`: Arc exposes it as an API dependency. Add it yourself only outside Arc. JDK 17 or later. All `GenerateValue` members are static.

## Make a concept generate its own value

Implement the marker that matches the factory and add a `public static` method named `create`:

```java
import io.cratis.fundamentals.concepts.*;
import java.util.UUID;

public record OrderId(UUID value) implements ConceptAs<UUID>, Generatable<OrderId> {
    public static OrderId create() {
        return new OrderId(GenerateValue.uuid());
    }
}

public record TicketNumber(String value) implements ConceptAs<String>, GeneratableInContext<TicketNumber> {
    public static TicketNumber create(GenerationContext context) {
        return new TicketNumber(GenerateValue.pattern("T-{yyyy}-#{6}", context, Checksum.LUHN));
    }
}
```

- `Generatable<T>` documents `static T create()`; `GeneratableInContext<T>` documents `static T create(GenerationContext)`. The JVM cannot enforce a static member, so the markers have no members: a wrong name or signature compiles. Keep the name `create`.
- Nothing in Arc or Chronicle calls `create` for you. Your code calls it.
- A value that already exists (from a request, an event or storage) is rebuilt with the record constructor, never with `create`.
- A string-backed identity (for example an `EventSourceId`) wraps a string strategy, or `GenerateValue.uuid().toString()`.
- Implement `io.cratis.fundamentals.concepts.ConceptAs`, not Arc's deprecated `io.cratis.arc.concepts.ConceptAs`.

## Generators

| Call | Returns |
| --- | --- |
| `uuid()` | `UUID` version 4. **Default for identities** |
| `uuidV7()`, `uuidV7(context)` | `UUID` version 7 |
| `ulid()`, `ulid(context)` | `String`, 26 uppercase Crockford base32 characters |
| `typeId(prefix)`, `typeId(prefix, context)` | `String`, `prefix_` then 26 lowercase characters; an empty prefix returns the suffix alone |
| `nanoId()`, `nanoId(size)`, `nanoId(size, alphabet)` | `String`; 21 characters of `A–Z a–z 0–9 _ -` by default. A custom alphabet needs an explicit size |
| `bytes(count)`, `bytes(count, encoding)` | `String`; `ValueEncoding.BASE64_URL` by default (unpadded), `HEX` (lowercase) or `BASE32` (uppercase RFC 4648, unpadded) |
| `integer(minimum, maximum)` | `long`, both bounds inclusive, unbiased |
| `pattern(pattern)`, `pattern(pattern, checksum)`, `pattern(pattern, context)`, `pattern(pattern, context, checksum)` | `String` (next section) |
| `hasValidChecksum(value, checksum)` | `boolean`; `Checksum.hasValidChecksum(value, checksum)` is the same check |

```java
var code   = GenerateValue.nanoId(8, "ABCDEFGHJKMNPQRSTVWXYZ23456789"); // readable, no look-alikes
var apiKey = GenerateValue.bytes(32);                                   // 43 URL-safe characters
var seed   = GenerateValue.bytes(20, ValueEncoding.BASE32);             // TOTP seed people can type
var ticket = GenerateValue.integer(100_000, 999_999);
var traceId = GenerateValue.typeId("order", context);                  // order_01j…
```

- Every generator uses `SecureRandom`.
- Context-free time-ordered forms read `Instant.now()` at the call. The context forms of `uuidV7`, `ulid` and `typeId` reject a time before the Unix epoch.
- Limits: TypeID prefix empty or up to 63 lowercase letters and `_`, starting and ending with a letter; NanoID size 1–256 and alphabet 2–256 distinct printable ASCII characters; 1–512 bytes; `minimum` ≤ `maximum`.
- Every invalid argument throws `IllegalArgumentException`. There are no generation-specific exception types.

## Patterns and check digits

The pattern language is in SKILL.md. Java specifics:

```java
GenerateValue.pattern("INV-{yyyy}{MM}-#{6}", context, Checksum.MOD97); // INV-202503-12345678
GenerateValue.pattern("[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}");          // K7QD-M2XP
GenerateValue.pattern("REF\\#?{3}#{2,4}");                              // REF#QXA12
GenerateValue.hasValidChecksum(received, Checksum.MOD97);
```

- Escapes are written twice in a Java string literal: `\\#` is the pattern `\#`, a literal `#`.
- Inside a class, escape `]`, `-` and `\`. A `[` cannot appear inside a class, and a leading `^` (negation) is rejected.
- A pattern needs at least one random token.
- `{yyyy}`, `{yy}`, `{MM}` and `{dd}` need a context form. A context-free form throws instead of reading today's date.
- `Checksum.LUHN` and `Checksum.MOD11` add one digit and `Checksum.MOD97` adds two. Payloads whose Mod11 check would be 10 are never produced, and a pattern that leaves no such payload throws.
- `hasValidChecksum` with `Checksum.NONE` throws. It returns `false` for a value without exact trailing check digits.

## Generation context

`new GenerationContext(now)` or `new GenerationContext(now, tenant)`. `now` is a `java.time.Instant` and must be in years 1–9999 (UTC). The tenant is a `String` and defaults to `GenerationContext.DEFAULT_TENANT` (`"00000000-0000-0000-0000-000000000000"`). Read the values with `getNow()` and `getTenant()`. Two contexts with the same time and tenant are equal.

The built-in generators never read the tenant. Pass a tenant only when your own factory reads `getTenant()`.

Create one context per operation and pass it to every factory in that operation, so their values share one instant. Take `now` from an injected `java.time.Clock`, never from scattered `Instant.now()` calls, so specs can fix it.

## Generate in a command handler

Call the factory in `handle`, route the event to the new identity, and return the value as the response:

```java
import io.cratis.arc.artifacts.Command;
import io.cratis.chronicle.eventSequences.EventForEventSourceId;
import io.cratis.chronicle.events.EventType;
import kotlin.Pair;

@EventType
public record OrderOpened(String customer) { }

@Command
public record OpenOrder(String customer) {
    public Pair<EventForEventSourceId, OrderId> handle() {
        var orderId = OrderId.create();
        var opened = new EventForEventSourceId(orderId.value().toString(), new OrderOpened(customer));
        return new Pair<>(opened, orderId);
    }
}
```

- The record has no component for the generated value, so neither the request nor the generated proxy carries it. It has no `@CommandKey` either: nothing exists yet to identify.
- A bare returned event is appended to the command key. Without a key, route it with `EventForEventSourceId`, whose event-source id is a `String`.
- `Pair` is `kotlin.Pair`. Arc consumes the routed event on the server and returns `OrderId` to the client as its scalar. Exactly one member may be a client value; a second one fails the build (`ARCKSP0109`). Use `kotlin.Triple` for one more server value.
- `handle` may instead return a `CompletionStage` of the same shape.
- Arc validates command inputs before `handle`. A value made inside `handle` is not validated, so the factory must only produce valid values.

For a context factory, ask for the clock as an unannotated `handle` parameter (resolved from Spring), and declare a `Clock` bean such as `Clock.systemUTC()`. A patterned value such as `TicketNumber` has few random bits, so when it is the event source, guard it as in the next section.

## Guard a new event source

To require that the new identity has no history, return `EventsWithConcurrencyScopes` with a scope that expects no matching event for that source. Use it whenever the generated value is the event source and has few random bits (a pattern, a short code, an integer), or whenever a create must never extend existing history. Inside `@Command public record OpenTicket(String subject)`:

```java
public Pair<EventsWithConcurrencyScopes, TicketNumber> handle(Clock clock) {
    var number = TicketNumber.create(new GenerationContext(clock.instant()));
    var mustBeNew = new ConcurrencyScopeBuilder().withEventSourceId().withExpectsNoMatchingEvent().build();
    var events = EventsWithConcurrencyScopes.builder()
        .event(number.value(), new TicketOpened(subject))
        .concurrencyScope(number.value(), mustBeNew)
        .build();
    return new Pair<>(events, number);
}
```

- `ConcurrencyScopeBuilder` is in `io.cratis.chronicle.eventSequences.concurrency`.
- If the source has history in any stream, the command fails with a `concurrencyViolation` validation result and nothing is appended. Recover with a new invocation, which draws a new number.
- The builder rejects a blank source, a second different scope for the same source and a batch without events.
- Alternatively keep a random UUID as the event source and record the number on the event under a Chronicle unique constraint (`cratis-chronicle-constrain-append`).

## Specs

Nothing can pin a value generated in `handle`. Read the value from the response, then assert its format and the event appended for it. `module` is the project's generated `ArcArtifactModule`:

```java
var configured = new CommandScenario<>(module, OpenOrder.class);
var chronicle = ChronicleCommandScenarios.chronicle(configured);

OrderId orderId;
try (var commands = new BlockingCommandScenario<>(configured)) {
    orderId = commands.execute(new OpenOrder("Contoso")).shouldSucceed().shouldHaveResponse(OrderId.class);
}

assertEquals(4, orderId.value().version());
chronicle.shouldHaveAppendedEvent(orderId.value().toString(), OrderOpened.class);
```

- When the handler takes a `Clock`, register a fixed one on `configured` before executing: `configured.addService(Clock.class, Clock.fixed(Instant.parse("2025-03-01T09:00:00Z"), ZoneOffset.UTC))`. Then assert the date part and `GenerateValue.hasValidChecksum(number.value(), Checksum.LUHN)`.
- To test a factory itself, call it with a fixed context: `TicketNumber.create(new GenerationContext(Instant.parse("2025-03-01T09:00:00Z")))`.
- The in-process Chronicle scenario does not evaluate concurrency scopes, so it cannot prove the new-source guard. It only replays a rejection you arrange.

## Secrets and causation

On the JVM, Arc records only the command's type and its command key in the causation appended with each event. It never records command properties, so a secret input such as a password or presented token does not reach causation and needs no marker. Never make a secret the command key or part of a computed key. Keep it out of event payloads, responses and logs too. Store a digest of a presented token (below), never the token.

## Not supported in this SDK

- **Name-based UUID (version 5).** Compute it with SHA-1. This gives the same value as the C# generator for the same namespace and UTF-8 name. `UUID.nameUUIDFromBytes` is version 3 (MD5), not a substitute.

  ```java
  static UUID uuidV5(UUID namespace, String name) {
      try {
          var sha1 = MessageDigest.getInstance("SHA-1");
          sha1.update(ByteBuffer.allocate(16).putLong(namespace.getMostSignificantBits())
              .putLong(namespace.getLeastSignificantBits()).array());
          var hash = sha1.digest(name.getBytes(StandardCharsets.UTF_8));
          hash[6] = (byte) ((hash[6] & 0x0f) | 0x50);
          hash[8] = (byte) ((hash[8] & 0x3f) | 0x80);
          var bits = ByteBuffer.wrap(hash, 0, 16);
          return new UUID(bits.getLong(), bits.getLong());
      } catch (NoSuchAlgorithmException e) {
          throw new IllegalStateException(e);
      }
  }
  ```

- **SHA-256 digest.** `HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(text.getBytes(StandardCharsets.UTF_8)))` gives the same 64 lowercase hex characters. Wrap the checked `NoSuchAlgorithmException` as above.
- **Generated handler parameters, freshness, captured values and their failures.** Call `create` in `handle` (Generate in a command handler) and guard the new event source when needed.
- **Spec pins, allowing generation, and scenario clock or tenant for generation.** Read the value from the response, inject a `Clock`, and test factories with a fixed context (Specs).
- **A not-audited marker.** Not needed: command properties never reach causation (Secrets and causation).

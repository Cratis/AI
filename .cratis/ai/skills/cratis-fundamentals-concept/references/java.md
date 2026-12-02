# Concepts in Java

## Contents

- Declare
- Build from a raw value
- Event-source identity
- How it travels
- Validation
- Protected values
- More Fundamentals types
- Gaps

## Declare

A concept is a `record` with one component implementing `ConceptAs<T>` from `io.cratis.fundamentals.concepts`; the record's `value()` accessor implements the interface. Validate in the compact constructor so an invalid concept cannot exist.

```java
import io.cratis.fundamentals.concepts.ConceptAs;
import java.util.Objects;

public record CustomerName(String value) implements ConceptAs<String> {
    public CustomerName {
        Objects.requireNonNull(value);
        if (value.isBlank()) throw new IllegalArgumentException("A customer needs a name.");
    }
}
```

- Keep the canonical single-value constructor public; the Arc mapper reconstructs the concept through it.
- Implement only the Fundamentals interface; the Arc and Chronicle `ConceptAs` types are deprecated aliases.
- Box the component: `Integer value` with `ConceptAs<Integer>`, never `int value`.
- `value()` is the only member the interface requires. A record supplies value equality; override `toString()` when logs and keys should show the bare value.
- Arc already exposes the `io.cratis:fundamentals` artifact; declare it yourself only in a module without Arc.

## Build from a raw value

Call the constructor when the type is known at compile time. When only the `Class` is known (a generic mapper, a converter), use the factory: it converts the raw value and runs your constructor, so validation still applies.

```java
import io.cratis.fundamentals.concepts.ConceptFactory;

var name = ConceptFactory.create(CustomerName.class, "Contoso");
```

| Call (`io.cratis.fundamentals.concepts`) | Gives |
| --- | --- |
| `ConceptAs.isConcept(type)` | `true` for a class implementing `ConceptAs`; `false` for `ConceptAs` itself. |
| `ConceptAs.valueTypeOf(type)` | The wrapped `Class`, such as `String.class`. |
| `ConceptFactory.create(type, value)` | A concept of `type` built from `value`. |
| `ConceptDescriptor.of(type)` | A cached descriptor with `getConceptType()`, `getValueType()`, `create(value)` and `valueOf(concept)`. Use it on a hot path. |

The factory builds the concept through the first shape it finds:

1. the canonical constructor of a one-component record (a package-private record works on the classpath);
2. a public static `of(value)` returning exactly the concept class;
3. a public single-argument constructor.

Arc's own mapper uses only a public single-value constructor, so keep the record and its constructor public in an application. In a named Java module, open the concept's package to reflection.

| Wrapped type | Raw values accepted besides the type itself |
| --- | --- |
| `String` | Anything, through `toString()`; a `BigDecimal` in plain notation. |
| `UUID` | Canonical text, or 16 bytes in the .NET `Guid` byte order. |
| `Integer`, `Long`, `Short`, `Byte` | A number or numeric text. A fraction or an overflow is rejected, never rounded. |
| `Double`, `Float`, `BigDecimal` | A number or numeric text. |
| `Boolean` | The text `true` or `false`, in any casing. |
| `LocalDate`, `LocalTime`, `OffsetDateTime` | ISO-8601 text. |
| Any other type | Only a value already of that type. |

Another concept passed as the raw value is unwrapped one level first.

| Failure | Thrown |
| --- | --- |
| The raw value cannot be converted | `IllegalArgumentException` naming the value's class, the wrapped type and the concept, with the cause attached. |
| The class is not a concept, or has none of the three shapes | `IllegalArgumentException` |
| The raw value or the class is `null` | `NullPointerException` |
| Your constructor or `of` rejects the value | Your own exception, unwrapped. |

## Event-source identity

The event source id is a string. Implement `EventSourceId` from `io.cratis.chronicle.concepts` for the identity of an event history. The blocking event sequence's `append` and `appendMany` take any `ConceptAs<String>`.

```java
import io.cratis.chronicle.concepts.EventSourceId;

public record CustomerId(String value) implements EventSourceId {}
```

## How it travels

| Surface | Behavior |
| --- | --- |
| JSON (Jackson in an Arc host) | Arc's Jackson module writes a concept as its scalar and reads it back through the canonical constructor. |
| Query arguments | Arc converts the raw value to the declared concept parameter. |
| Chronicle events, read models, reducer state | One serializer writes the bare value; the event schema is the scalar's schema. |
| Command keys | Arc's Chronicle integration accepts a key that is a concept wrapping `String`, `UUID` or a number. |
| Generated TypeScript proxies and OpenAPI | The concept is erased to the mapped type of its value; no wrapper class is emitted. |
| Spring Data JPA | Not automatic: one `@Converter(autoApply = false)` `AttributeConverter` per concept, applied with `@Convert`; an identifier is a one-column record `@Embeddable` used as `@EmbeddedId`. |
| Spring Data MongoDB | Not automatic: one `@WritingConverter` and one `@ReadingConverter` per concept in the single `MongoCustomConversions.create` configuration. |
| JSON with a mapper you own, outside Arc and Chronicle | The optional `io.cratis:fundamentals-jackson` artifact: see [Standalone JSON](java-json.md). Never add its modules to Arc's mapper. |

```java
@Converter(autoApply = false)
public class CustomerNameConverter implements AttributeConverter<CustomerName, String> {
    @Override
    public String convertToDatabaseColumn(CustomerName attribute) {
        return attribute == null ? null : attribute.value();
    }

    @Override
    public CustomerName convertToEntityAttribute(String dbData) {
        return dbData == null ? null : new CustomerName(dbData);
    }
}
```

## Validation

A shared rule is a Spring `@Component` implementing `FundamentalsConceptValidator<T>` (`io.cratis.arc.validation`); Arc runs it wherever the concept appears in a command or query.

```java
@Component
public final class CustomerNameValidator implements FundamentalsConceptValidator<CustomerName> {
    @Override
    public Class<CustomerName> getConceptType() {
        return CustomerName.class;
    }

    @Override
    public List<ValidationResult> validate(CustomerName concept) {
        return concept.value().length() > 100
            ? List.of(ValidationResult.error("The name is too long."))
            : List.of();
    }
}
```

To skip concept validators for one direct member of one exact owner type, register a Spring bean of `new ConceptValidationExclusion(RegisterCustomer.class, "name")` (`io.cratis.arc.validation`). The member must be public and typed as a concept; other rules on the owner still run.

## Protected values

Annotate the concept with `@Pii(description = "...")` from `io.cratis.chronicle.compliance`; every event property of that type is personal data. Never mark an `EventSourceId` concept as personal data. An operational secret takes `@Encrypted` (`io.cratis.chronicle.confidentiality`), optionally with `scope = EncryptionScope.Namespace` or `EncryptionScope.Global`; never combine it with `@Pii` or put it on an `EventSourceId`.

## More Fundamentals types

The same artifact holds correlation ids, result types, name casing, storage naming policies and geospatial values: see [Other Fundamentals types](java-primitives.md).

Correlation id: `CorrelationIdContext` in `io.cratis.fundamentals.execution`; share `CorrelationIdContext.shared()`, which Chronicle reads, and see [Correlation id](./java-primitives.md#correlation-id) for binding it.

## Gaps

- No implicit conversion; construct and call `value()` explicitly.
- JPA and Spring Data MongoDB need a converter per concept, as above.
- The event-source concept wraps a `String`; hold a UUID identity as its string form.

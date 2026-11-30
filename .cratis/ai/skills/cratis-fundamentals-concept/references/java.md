# Concepts in Java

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

Keep the canonical single-value constructor public; the Arc mapper reconstructs the concept through it. Implement only the Fundamentals interface; the Arc and Chronicle `ConceptAs` types are deprecated aliases.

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

## Gaps

- No implicit conversion; construct and call `value()` explicitly.
- JPA and Spring Data MongoDB need a converter per concept, as above.
- The event-source concept wraps a `String`; hold a UUID identity as its string form.

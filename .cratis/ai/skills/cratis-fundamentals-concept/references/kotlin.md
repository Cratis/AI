# Concepts in Kotlin

## Declare

A concept is a `data class` implementing `ConceptAs<T>` from `io.cratis.fundamentals.concepts`, with one constructor value and `value()` returning it. Validate the value in `init` so an invalid concept cannot exist.

```kotlin
import io.cratis.fundamentals.concepts.ConceptAs

data class CustomerName(private val name: String) : ConceptAs<String> {
    init { require(name.isNotBlank()) { "A customer needs a name." } }
    override fun value(): String = name
}
```

- Keep one public single-value constructor; the Arc mapper reconstructs the concept through it.
- Import `io.cratis.fundamentals.concepts.value` to read `concept.value` instead of `concept.value()`.
- Prefer a `data class` to a `@JvmInline value class` when Java code touches the type; the value class's mangled signatures are awkward from Java.
- `io.cratis.arc.concepts.ConceptAs` and `io.cratis.chronicle.concepts.ConceptAs` are deprecated aliases; implement the Fundamentals interface.

## Event-source identity

The event source id is a string. Implement `EventSourceId` from `io.cratis.chronicle.concepts` (a `ConceptAs<String>`) for the identity of an event history; the `append`, `appendMany` and related extension functions in `io.cratis.chronicle.concepts` take any `ConceptAs<String>`.

```kotlin
import io.cratis.chronicle.concepts.EventSourceId

data class CustomerId(private val id: String) : EventSourceId {
    override fun value(): String = id
}
```

## How it travels

| Surface | Behavior |
| --- | --- |
| JSON (Jackson in an Arc host) | Arc's Jackson module writes a concept as its scalar and reads it back through the single-value constructor. |
| Query arguments | Arc converts the raw value to the declared concept parameter. |
| Chronicle events, read models, reducer state | One serializer writes the bare value; the event schema is the scalar's schema, so adopting a concept on an existing property changes no stored event. |
| Command keys | Arc's Chronicle integration accepts a key that is a concept wrapping `String`, `UUID` or a number. |
| Generated TypeScript proxies and OpenAPI | The concept is erased to the mapped type of its value; no wrapper class is emitted. |
| Spring Data JPA | Not automatic: write one `@Converter(autoApply = false)` `AttributeConverter<Concept, Scalar>` per concept and apply it with `@Convert`; map an identifier as a one-column `@Embeddable` with `@EmbeddedId`. |
| Spring Data MongoDB | Not automatic: register one `@WritingConverter` and one `@ReadingConverter` per concept in the single `MongoCustomConversions.create` configuration. |

```kotlin
@Converter(autoApply = false)
class CustomerNameConverter : AttributeConverter<CustomerName, String> {
    override fun convertToDatabaseColumn(attribute: CustomerName?): String? = attribute?.value()
    override fun convertToEntityAttribute(dbData: String?): CustomerName? = dbData?.let(::CustomerName)
}
```

## Validation

A shared rule is a Spring `@Component` implementing `FundamentalsConceptValidator<T>` (`io.cratis.arc.validation`, with `ValidationResult` from `io.cratis.arc.results`); Arc runs it wherever the concept appears in a command or query, and merges it with rules on the owning property.

```kotlin
@Component
class CustomerNameValidator : FundamentalsConceptValidator<CustomerName> {
    override val conceptType: Class<CustomerName> = CustomerName::class.java

    override fun validate(concept: CustomerName): List<ValidationResult> =
        if (concept.value().length > 100) listOf(ValidationResult.error("The name is too long.")) else emptyList()
}
```

To skip concept validators for one direct member of one exact owner type, register a Spring bean of `ConceptValidationExclusion(RegisterCustomer::class.java, "name")` (`io.cratis.arc.validation`). The member must be public and typed as a concept; other rules on the owner still run.

## Protected values

Annotate the concept with `@Pii(description = "...")` from `io.cratis.chronicle.compliance`; every event property of that type is personal data. Never mark an `EventSourceId` concept as personal data. An operational secret takes `@Encrypted` (`io.cratis.chronicle.confidentiality`), optionally with `scope = EncryptionScope.Namespace` or `EncryptionScope.Global`; never combine it with `@Pii` or put it on an `EventSourceId`.

## Gaps

- No implicit conversion; construct and call `value()` explicitly.
- JPA and Spring Data MongoDB need a converter per concept, as above.
- The event-source concept wraps a `String`; hold a UUID identity as its string form.

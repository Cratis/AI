# Arc wire types in Java

## Contents

- JSON conventions
- Scalar mapping
- Enums
- Polymorphic types
- Maps
- The mapper

How Java contract types travel as JSON and which TypeScript type the generated client gets. Names are illustrative.

## JSON conventions

- Property names are camel-cased: `Title` becomes `title`. A name that starts with two uppercase letters, such as `URLValue`, stays unchanged. Generated TypeScript uses the same names.
- Null properties are omitted when writing. A `@Nullable` or otherwise nullable component becomes an optional TypeScript member.
- Dates and durations are ISO-8601 text, never numeric timestamps.
- A `ConceptAs` value travels as its underlying scalar, not as an object.
- Do not rename contract members with `@JsonProperty`: the generated client follows the declared names, and generation refuses a renamed command member. `@JsonIgnore` removes a member from the contract on both sides.

## Scalar mapping

| Java type | TypeScript type | JSON |
| --- | --- | --- |
| `String`, `char`, `Character` | `string` | string |
| `boolean`, `Boolean` | `boolean` | boolean |
| `byte`, `short`, `int`, `long`, `float`, `double` and their boxes, `BigDecimal`, `BigInteger` | `number` | number |
| `java.util.UUID` | `Guid` (`@cratis/fundamentals`) | string |
| `java.time.LocalDate` | `DateOnly` (`@cratis/fundamentals`) | `yyyy-MM-dd` |
| `java.time.LocalTime` | `TimeOnly` (`@cratis/fundamentals`) | time text, at most seven fractional digits |
| `LocalDateTime`, `Instant`, `OffsetDateTime`, `ZonedDateTime` | `Date` | ISO-8601 date-time |
| `OffsetTime`, `Duration`, `Period` | `string` | ISO-8601 text |
| `List`, `Set`, `Collection`, arrays | `T[]` | array |
| enum | generated numeric enum | integer |

A JavaScript `Date` keeps neither the original offset nor the zone, and `LocalDateTime` gains the browser's zone. Use `Instant` for a moment in time and `LocalDate` or `LocalTime` for calendar values. `long`, `BigDecimal` and `BigInteger` values beyond JavaScript's safe integer or double precision lose precision in the client; carry such values as a `String`. A `LocalTime` finer than 100 ns is rejected rather than rounded.

## Enums

An ordinary enum is written as its ordinal, so reordering or inserting entries changes the wire. Reading accepts the integer or the entry name (case-insensitive); anything else is a malformed request.

For stable or explicit values implement `ArcEnum` (`io.cratis.arc.concepts`):

```java
public enum ParcelState implements ArcEnum {
    @ArcEnumValue(10) REGISTERED(10),
    @ArcEnumValue(20) RELEASED(20);

    private final int wireValue;

    ParcelState(int wireValue) { this.wireValue = wireValue; }

    @Override
    public int value() { return wireValue; }
}
```

- Put `@ArcEnumValue(n)` (`io.cratis.arc.concepts`) on every entry and keep it equal to what `value()` returns; a missing or conflicting value fails the build.
- `@Flags` on the enum marks a bit field: the generated TypeScript enum gains an `all<Name>` constant that combines every nonzero member. The server still reads only declared entries, so a combination such as `READ | WRITE` is accepted only when the enum declares an entry with that value.

## Polymorphic types

Declare the property as an interface or abstract class and mark every concrete implementation with `@DerivedType` (`io.cratis.fundamentals.serialization`):

```java
public interface Shape {}

@DerivedType("circle")
public record Circle(int radius) implements Shape {}

@DerivedType("square")
public record Square(int side) implements Shape {}

@Command
public record DrawShape(Shape shape) {
    public void handle() {}
}
```

Each type goes in its own file.

- The identifier must be nonblank, unique within its base type and never change once clients or stored data use it. Arc writes it as the `_derivedTypeId` member and uses it to pick the class when reading; a non-null value without a known identifier is rejected.
- Do not put `@DerivedType` on an interface, and do not use an ordinary concrete class as the polymorphic base (`ARCKSP0305`).
- The Spring Boot starter registers every hierarchy the generator saw. A hierarchy that comes from a library the generator never processed needs a registrar bean:

```java
@Bean
DerivedTypeRegistrar externalShapes() {
    return registry -> registry.register(Shape.class, ExternalCircle.class);
}
```

Declaring your own `DerivedTypeRegistry` bean replaces Arc's registry, generated registrations included; prefer a `DerivedTypeRegistrar`. The older `io.cratis.arc.polymorphism.DerivedType` annotation is deprecated.

## Maps

A `java.util.Map` property is supported when the key is `String`, no entry is nullable and every leaf is a string, boolean, character, byte, short or integer; values may be lists or nested maps of those. It becomes `Record<string, …>` in TypeScript. Other key types, nullable entries, floating-point leaves and maps of models are rejected at generation: model them as a list of entries instead.

## The mapper

The Spring Boot starter configures the application's Jackson mapper with these conventions, so conventional controllers and Arc endpoints share one wire format. Keep it:

- Do not add the Fundamentals `ConceptsModule` or `DerivedTypesModule` to it, and leave out its `EnumModule`: Arc has its own concept, polymorphism and enum handling. Spring's automatic Jackson module discovery (`spring.jackson.find-and-add-modules`) picks up `ConceptsModule` when its artifact is on the runtime classpath, which changes how concepts travel.
- Mapper types live in `tools.jackson`; Jackson annotations stay in `com.fasterxml.jackson.annotation`.
- If the application supplies its own mapper, pass it through `ArcObjectMapper.configure(mapper)` (`io.cratis.arc.json`) and use the returned copy; the argument is not changed.
- Outside Spring, build the mapper yourself:

```java
static ObjectMapper mapperFor(ArcArtifactModule module) {
    var registry = new ConcurrentDerivedTypeRegistry();
    ArcArtifactModuleRegistry.registerDerivedTypes(module, registry);
    return ArcObjectMapper.create(registry);
}
```

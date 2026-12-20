# Go: event and read-model field shapes

One compiled plan gives both the stored JSON and the registered schema, so a type either works for both or fails registration. A value the type allows but the plan cannot store, such as a nil entry in a collection, fails later, when it is encoded. Read models follow the same rules except for binary fields. Names below are illustrative.

## Field shapes

| Go field | Stored as |
| --- | --- |
| Untagged exported field | Property with the Go spelling (`URLValue` stays `URLValue`); the client naming policy can change this |
| `json:"name"` | That exact property name; wins over any naming policy. Use it for every contract shared with another language |
| `string`, numbers, `bool` and named types over them | JSON scalar; zero and `false` are stored |
| `time.Time` | RFC 3339 string |
| `uuid.UUID` (`github.com/google/uuid`) | Lowercase dashed UUID string |
| `[]byte` or a named byte slice | Base64 string; placement rules below |
| Nested struct | Nested object under the same rules |
| Embedded struct or pointer to struct | Its fields are promoted into the enclosing object, in the order and with the name-conflict rules of `encoding/json`. Fields under a nil embedded pointer are omitted |
| Slice, array, `map[string]T` | Array or object; a nil slice or map is omitted, an empty one is stored |
| Pointer | Nullable; nil is omitted and differs from a present zero |
| `json:"-"`, `omitempty`, `omitzero` | Excluded, or omitted as in `encoding/json` |

Refused at registration: interface fields without a derived codec, custom JSON or text marshalers, maps with non-string keys, a `json` tag option other than `omitempty` or `omitzero`, and two direct fields of one struct that store under the same property name. Embed exported struct types: an embedded pointer to an unexported struct type registers but cannot be decoded.

Refused at encoding, so the append or read-model write returns an error and nothing is sent: a nil element in a slice or array, and a nil value in a map. The type registers; only the offending value fails.

Binary (`[]byte`) placement:

| Placement | Event | Read model |
| --- | --- | --- |
| Direct field of the root struct, `[]byte` or `*[]byte`, including one promoted from an embedded struct | Yes | Yes |
| Inside a nested struct | Yes | Refused at registration |
| Direct root field `[][]byte` | Yes | Yes (array of base64 strings; a nil element reads back as empty) |
| Any other slice or array element, value of a map, inside an interface value, or on a protected, indexed, unique, subject or key field | Refused at registration | Refused at registration |

A type that holds binary anywhere must also use plain ASCII property names that are unique ignoring case; a nested struct in it cannot have a property named `id`, and the struct holding the bytes cannot have one named `value`.

Value types from `github.com/cratis/fundamentals.go/concepts` are supported: `concepts.UUID`, `concepts.DateOnly` (`"2026-01-02"`), `concepts.TimeOnly`, `concepts.TimeSpan`, and domain concepts implementing `concepts.Concept[T]`. An invalid concept fails with an error matching `concepts.ErrInvalidConcept`.

## Enums by name and value (opt-in)

A named integer is stored as a plain number. Declare a member table only when another client needs the enum's names too:

```go
type DockStatus int32
const (
    Free DockStatus = 0
    Occupied DockStatus = 1
)

codecs, err := serialization.NewCodecs(serialization.Enum(
    serialization.EnumMember[DockStatus]{Name: "Free", Value: Free},
    serialization.EnumMember[DockStatus]{Name: "Occupied", Value: Occupied},
))
if err != nil { return err }
_, err = chronicle.RegisterEvent[DockStatusChanged](registry, events.WithCodecs(codecs))
```

Import `github.com/cratis/chronicle.go/serialization`. Pass the same set to a read model with `readmodels.WithCodecs(codecs)`.

- The type must be your own named type over `int32`. Writes store the number and accept declared values only; reads accept the number or the name, case-insensitively.
- `serialization.Flags(members...)` declares a flags enum; declare every allowed combination as a member.
- Allowed placements are a direct field `T`, `*T` or `[]T`. Enums inside maps or nested collections, and enums on protected fields, are refused.

## Interface fields with a closed set of types (opt-in)

```go
codecs, err := serialization.NewCodecs(
    serialization.Derived[Carrier, *Courier]("courier"),
    serialization.Derived[Carrier, Locker]("locker"),
)
```

Pass the set with `events.WithCodecs` and `readmodels.WithCodecs` on every event and model that holds a `Carrier`.

- The first type argument is the interface; the second is a named struct or pointer to one. The **exact** dynamic type is matched: registering `*Courier` does not admit `Courier`.
- Each value is stored with a `_derivedTypeId` property holding the discriminator. Keep discriminators stable; changing one is a contract change.
- Inside a derived value, untagged field names are camel-cased (`Name` becomes `name`) whatever the client naming policy. Tag the fields when the names are shared.
- Not available for protected (personal-data) fields.

## Errors

Registering a shape the SDK cannot store returns an error matching `chronicle.ErrUnsupported`; an invalid declaration matches `chronicle.ErrInvalidConfiguration`. Use `errors.As` with `*declarations.DeclarationError` (package `github.com/cratis/chronicle.go/declarations`) for a malformed `chronicle:"..."` field tag. A value that cannot be encoded, such as an undeclared enum value or an unregistered concrete type behind an interface, fails the append before anything is sent.

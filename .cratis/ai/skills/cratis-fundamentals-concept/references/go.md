# Concepts in Go

## Contents

- Packages
- Choose the shape
- Declare
- Built-in scalars and invariant wrappers
- Validating decoders
- Shared scalars
- SQL, UUID libraries and legacy GUID text
- Recognize and check
- Arc
- Chronicle
- Gaps
- Done when

Names such as `CustomerID`, `ProjectName` and `Quantity` are illustrative.

## Packages

- `github.com/cratis/fundamentals.go/concepts`: the marker `Concept[T]`, the shared scalars `UUID`, `DateOnly`, `TimeOnly` and `TimeSpan` with their constructors and parsers, the recognizer `Underlying`, the shape check `CheckJSON`, `ParseDotNetGUID` and the error types.
- `github.com/cratis/fundamentals.go/concepts/conceptstypes`: the compile-time recognizer for generators and analyzers.
- `github.com/cratis/arc.go/concepts`: aliases of the marker and the four scalars with their constructors and parsers. The types are identical, so models in an Arc application need only this import; import Fundamentals for the recognizer, shape check, .NET GUID parse and error types.

No dependency-injection container is involved, and there is no base type, tagged-ID generic or generator for concepts: the forwarding is written by hand.

Edge case: to spell property or stored model names the way a Cratis .NET service does, read [go-naming.md](go-naming.md).

## Choose the shape

- **Concept (default for an identity or any value with custom codecs):** a defined type with the marker and four codecs. Arc and Chronicle then know its scalar for schemas, codec checks and validation.
- **Plain named primitive:** a defined string, bool or numeric type with no codec methods serializes as its kind without a marker. Never give it custom codecs without also declaring the marker: Chronicle rejects unmarked custom codecs at registration, and Arc has no schema for them.
- **Invariant-protecting wrapper:** a struct with one named private field, a constructor, and the same marker and codecs. Choose it when literals and conversions must not bypass the parser, which a defined scalar allows.

Not a concept: a type alias (it stays interchangeable with the aliased type and carries no methods), a multi-field value (a model), a timestamp (use `time.Time`; the calendar scalars carry no zone), or a type defined over another concept (declare the final scalar with its own marker and codecs).

## Declare

The marker `ConceptValue` and the encoders `MarshalText` and `MarshalJSON` take a value receiver; the decoders `UnmarshalText` and `UnmarshalJSON` take a pointer receiver. A defined type inherits no methods, so the marker alone is invalid: without forwarding, a UUID-backed type encodes as a byte array, a defined `TimeSpan` as a tick integer, and a defined `DateOnly` or `TimeOnly` as an empty object. A decoder on the value is rejected; it would decode into a copy.

```go
package customers

import "github.com/cratis/fundamentals.go/concepts"

type CustomerID concepts.UUID

var _ concepts.Concept[concepts.UUID] = CustomerID{}

func (id CustomerID) ConceptValue() concepts.UUID      { return concepts.UUID(id) }
func (id CustomerID) MarshalText() ([]byte, error)     { return concepts.UUID(id).MarshalText() }
func (id CustomerID) MarshalJSON() ([]byte, error)     { return concepts.UUID(id).MarshalJSON() }
func (id *CustomerID) UnmarshalText(data []byte) error { return (*concepts.UUID)(id).UnmarshalText(data) }
func (id *CustomerID) UnmarshalJSON(data []byte) error { return (*concepts.UUID)(id).UnmarshalJSON(data) }

func NewCustomerID() (CustomerID, error) {
	id, err := concepts.NewUUID()
	return CustomerID(id), err
}

func ParseCustomerID(text string) (CustomerID, error) {
	id, err := concepts.ParseUUID(text)
	return CustomerID(id), err
}
```

The `var _` assertion checks only the marker's result type; the recognizer checks the codecs. Provide a parse or constructor function so callers never build the value from unchecked text.

`T` must be exactly `string`, `bool`, a sized or platform-width signed or unsigned integer, `float32`, `float64` or a shared scalar. A defined replacement (your own named string), `uintptr`, a pointer, a container, an interface, a complex number or a timestamp is rejected.

A calendar concept (`type DeliveryDate concepts.DateOnly`, likewise `TimeOnly` and `TimeSpan`) uses the same marker and encoders; its decoders decode into the scalar first, then assign:

```go
func (d *DeliveryDate) UnmarshalJSON(data []byte) error {
	var value concepts.DateOnly
	if err := value.UnmarshalJSON(data); err != nil {
		return err
	}
	*d = DeliveryDate(value)
	return nil
}
```

## Built-in scalars and invariant wrappers

`string`, `bool` and the numeric types have no codec methods, so write all four over the standard encodings. Reject JSON `null` explicitly: decoding `null` into a plain value is a silent no-op.

```go
type ProjectName string

var _ concepts.Concept[string] = ProjectName("")

func (n ProjectName) ConceptValue() string             { return string(n) }
func (n ProjectName) MarshalText() ([]byte, error)     { return []byte(n), nil }
func (n ProjectName) MarshalJSON() ([]byte, error)     { return json.Marshal(string(n)) }
func (n *ProjectName) UnmarshalText(data []byte) error { *n = ProjectName(data); return nil }
func (n *ProjectName) UnmarshalJSON(data []byte) error {
	var value *string
	if err := json.Unmarshal(data, &value); err != nil {
		return err
	}
	if value == nil {
		return errors.New("project name must not be null")
	}
	*n = ProjectName(*value)
	return nil
}
```

The text form must be the canonical literal of the JSON value: standard JSON map keys and Arc query arguments go through the text codec.

An invariant wrapper holds the scalar in one **named** private field (any embedded field in a struct that declares the marker is rejected) and routes every decoder through the constructor:

```go
type Quantity struct{ value int32 }

var _ concepts.Concept[int32] = Quantity{}

func NewQuantity(value int32) (Quantity, error) {
	if value <= 0 {
		return Quantity{}, errors.New("quantity must be positive")
	}
	return Quantity{value}, nil
}

func (q Quantity) ConceptValue() int32          { return q.value }
func (q Quantity) MarshalText() ([]byte, error) { return strconv.AppendInt(nil, int64(q.value), 10), nil }
func (q Quantity) MarshalJSON() ([]byte, error) { return json.Marshal(q.value) }

func (q *Quantity) UnmarshalText(data []byte) error {
	value, err := strconv.ParseInt(string(data), 10, 32)
	if err != nil {
		return err
	}
	return q.assign(int32(value))
}

func (q *Quantity) UnmarshalJSON(data []byte) error {
	var value *int32
	if err := json.Unmarshal(data, &value); err != nil {
		return err
	}
	if value == nil {
		return errors.New("quantity must not be null")
	}
	return q.assign(*value)
}

func (q *Quantity) assign(value int32) error {
	candidate, err := NewQuantity(value)
	if err != nil {
		return err
	}
	*q = candidate
	return nil
}
```

## Validating decoders

Direct forwarding is for passthrough codecs. To reject a syntactically valid value, decode into a temporary, check, then assign; checking after forwarding is too late because the target has already changed. Apply the same sequence to `UnmarshalJSON` and `Scan`.

```go
func (id *CustomerID) UnmarshalText(data []byte) error {
	var value concepts.UUID
	if err := value.UnmarshalText(data); err != nil {
		return err
	}
	if value.IsZero() {
		return errors.New("customer id must be nonzero")
	}
	*id = CustomerID(value)
	return nil
}
```

## Shared scalars

| Scalar | Zero value | Canonical text | Accepted input |
| --- | --- | --- | --- |
| `UUID` | All zero | Lowercase dashed `8-4-4-4-12` | Exactly dashed `8-4-4-4-12`, either hex case |
| `DateOnly` | `0001-01-01` | `yyyy-MM-dd` | `yyyy-MM-dd`, years 1 to 9999; impossible dates fail |
| `TimeOnly` | Midnight | `HH:mm:ss.fffffff`, always seven fraction digits | `HH:mm:ss` with an optional one-to-seven-digit fraction |
| `TimeSpan` | Zero | `[-][d.]HH:mm:ss[.fffffff]`, fraction only when nonzero | The same format |

- Every shared scalar's JSON is its canonical text as a JSON string. The decoders reject `null` and leave the target unchanged on failure.
- Zero values are valid, so model absence with a pointer, never with zero.
- Time values count 100-nanosecond ticks, not nanoseconds. `TimeSpan` keeps the full signed 64-bit tick range, so converting to `time.Duration` can overflow, and it is not ISO-8601.
- `UUID` bytes are in RFC network order, not .NET's mixed-endian byte-array order: exchange UUIDs as text.
- `NewUUID` returns a random version 4 UUID and an error to handle; `IsZero` tests for the empty UUID.
- Parse canonical text with `ParseUUID`, `ParseDateOnly`, `ParseTimeOnly` and `ParseTimeSpan`; each returns the value and an error. `String()` returns the canonical text.
- `NewDateOnly(year, month, day)` validates; `Date()` returns the parts. `NewTimeOnly(ticks)` takes ticks since midnight within one day. A `TimeSpan` is a tick count converted directly. `Ticks()` reads either.

## SQL, UUID libraries and legacy GUID text

- **SQL (UUID only):** forward `func (id CustomerID) Value() (driver.Value, error) { return concepts.UUID(id).Value() }` and `func (id *CustomerID) Scan(src any) error { return (*concepts.UUID)(id).Scan(src) }`. `Value` writes canonical text, zero included, never NULL. `Scan` accepts dashed text or exactly 16 RFC-order bytes and rejects NULL: use `sql.Null[CustomerID]` or a pointer for a nullable column, and read a SQL Server `uniqueidentifier` as text. The other shared scalars have no SQL codecs.
- **Other UUID libraries:** a 16-byte RFC-order UUID type converts with a plain type conversion in both directions; no bytes are reordered.
- **Legacy .NET text:** `concepts.ParseDotNetGUID(text)` accepts the other .NET GUID text forms and returns a `concepts.UUID`. Use it only to import an existing .NET text contract, never from the forwarding codecs, and bound the input length first: it has no length cap. Empty or rejected input returns `UUID{}` and an error, so check `err` first. A valid all-zero input succeeds with the all-zero UUID, and in the legacy forms some components that hold nothing but a `+` or `0x` prefix read as zero, so then check `IsZero()` as in Validating decoders before you use the result as an identity.

## Recognize and check

```go
representation, recognized, err := concepts.Underlying(reflect.TypeFor[CustomerID]())
// recognized == true, representation.Kind == concepts.KindUUID, err == nil

data, err := json.Marshal(id)
if err == nil {
	err = concepts.CheckJSON(representation, data) // then send these same bytes
}
```

- `Underlying` reads type metadata only: it never calls your methods or builds values, and is safe to call concurrently. It strips and counts pointer layers (structure, not nullability). The four shared scalars are recognized directly. An ordinary unmarked type returns `false` with no error; a malformed declaration returns an error.
- `Representation` fields: `Type` (the exact scalar), `Kind`, `Declared` (the input without pointers), `PointerDepth`.
- Kinds: `KindString`, `KindBool`, `KindInt`, `KindInt8`, `KindInt16`, `KindInt32`, `KindInt64`, `KindUint`, `KindUint8`, `KindUint16`, `KindUint32`, `KindUint64`, `KindFloat32`, `KindFloat64`, `KindUUID`, `KindDateOnly`, `KindTimeOnly`, `KindTimeSpan`; `KindInvalid` is zero. `String()` gives the stable lowercase name. Switch on the kind instead of comparing types.
- Errors: `errors.Is(err, concepts.ErrInvalidConcept)`; `errors.As` into `*concepts.TypeError` exposes `Type`, `Underlying`, `Reason` and `Method`. Reasons: `ReasonNilType`, `ReasonInvalidMethod`, `ReasonPointerMethod`, `ReasonInterface`, `ReasonUnsupportedType`, `ReasonNestedConcept`, `ReasonRecursiveType`, `ReasonMissingCodec`, `ReasonValueUnmarshaler`, `ReasonMissingForwarding`, `ReasonEmbeddedFields`. Compare `Reason`, never the message, and handle unknown reasons.
- `CheckJSON` accepts surrounding whitespace and rejects `null`, containers, the wrong token type and out-of-width numbers. Integers must be integer literals: a fraction or exponent fails even when the value is integral. A shared scalar's string must parse and equal its canonical text. An invalid representation fails with `ErrInvalidConcept`; invalid data fails with an ordinary error.
- Shape is not validity: `CheckJSON` proves the bytes are an instance of the scalar, not that the value is allowed in the domain or equals what the marker returns. Domain rules belong in constructors, validating decoders and concept validators.
- Compile time: `conceptstypes.Underlying(t types.Type)` follows the same rules, returning `types.Type` fields and a `*conceptstypes.TypeError` that also matches `concepts.ErrInvalidConcept`. Pass fully type-checked types that you load yourself.

## Arc

- **Fail at startup:** call `serialization.ValidateType(reflect.TypeFor[RegisterCustomer]())` (package `github.com/cratis/arc.go/serialization`) when registering each command, query and model type. It checks the whole type graph without calling your code; `serialization.Marshal` and `serialization.Unmarshal` run the same check, then encode and bind with the concept's own codecs, never `ConceptValue`.
- **Absent versus zero:** use `*CustomerID`, or `serialization.Optional[CustomerID]` when missing and null must differ: the zero value is missing, `serialization.Null[CustomerID]()` is explicit null, `serialization.Some(id)` is present.
- **Query arguments:** bound through the text decoder, so it must accept the same canonical text as the JSON decoder.
- **Map keys:** only string-kinded keys are accepted, written verbatim without the text codec.
- **Schema:** a concept gets its scalar's schema: `UUID`, `DateOnly` and `TimeOnly` as strings with formats `uuid`, `date` and `time`, `TimeSpan` as a string described as a .NET duration, numbers as integer or number. `arc.RegisterSchema[T](builder, document)` supplies a schema for a non-concept type with custom codecs; concepts never need it.
- **Validation:** register one concept validator per exact type on a `validation.Registry` (its zero value is usable):

  ```go
  err := validation.RegisterConcept[ProjectName](&registry, validation.ValidatorFunc[ProjectName](
	func(ctx context.Context, name ProjectName) ([]validation.Result, error) {
		if len(name) > 64 {
			return []validation.Result{{Severity: validation.Error, Message: "Project name is too long"}}, nil
		}
		return nil, nil
	}))
  ```

  It runs for each occurrence in the validated graph as an opaque leaf, and findings attach to the member that holds the concept. Use `validation.RegisterScopedConcept[T](&registry, factory, keys...)` when the validator needs scoped dependencies, or mark a validator `//arc:validator concept=true` for generation. Tag a field `validate:"skipConcept"` to skip the concept validator for that field only.
- **Event source:** in `github.com/cratis/arc.go/integrations/chronicle` the source is, in order: the command's `GetEventSourceID() chronicle.EventSourceID`; `CommandOptions.Source` set through `chronicle.ConfigureCommand[C](integration, options)`; the first exported field typed `EventSourceID`, implementing `AsEventSourceID() chronicle.EventSourceID`, tagged `arc:"key"` or accepted by the integration's `SemanticSource` option (its `AsEventSourceID`, `MarshalText`, string or integer value becomes the ID); otherwise a new ID from `chronicle.NewEventSourceID()`. Event-source IDs are arbitrary strings; a UUID concept is not an event source by itself.
- **MongoDB:** `mongodb.NewRegistry(reflect.TypeFor[Customer]())` from the separate `github.com/cratis/arc.go/integrations/mongodb` module returns a `*bson.Registry` that stores each concept as its scalar: `UUID` as a standard binary UUID, `DateOnly` as a UTC-noon date-time, `TimeOnly` as a date-time truncated to milliseconds, `TimeSpan` as text, other scalars natively. Each concept's JSON is shape-checked on write and read. Reads also accept a UUID stored as text and a document holding a single `Value` or `value` field; explicit null in a non-pointer concept field fails.
- **TypeScript generator:** uses the compile-time recognizer; a concept becomes `string`, `boolean`, `number`, `Guid`, `DateOnly`, `TimeOnly` or `TimeSpan` on the client, nullable when declared through a pointer.

## Chronicle

- `chronicle.RegisterEvent[CustomerRegistered](registry)` and `chronicle.RegisterReadModel[CustomerSummary](registry)` (package `github.com/cratis/chronicle.go`) recognize every concept in the type. An invalid declaration fails with an error matching `chronicle.ErrInvalidConfiguration`, `concepts.ErrInvalidConcept` and `*concepts.TypeError` together.
- A concept is described by its scalar's schema, with formats `uuid`, `date`, `time` and `duration` for the shared scalars. Its JSON is shape-checked on serialization and deserialization, so a codec that emits the wrong shape fails at the call instead of reaching storage.
- A projection literal aimed at a concept property is checked against the scalar's format and range.
- Distinct identity concepts are not equated through their underlying strings.
- Concepts work in slices and as values of string-keyed maps. Integer concepts nested under maps or polymorphic values must stay within ±2^53.
- Not supported: concept map keys (key maps by a plain `string`) and unmarked types with custom codecs (declare the marker, or use a plain named primitive without codecs).

## Gaps

- No implicit conversion. The generators are `concepts.NewUUID` and `chronicle.NewEventSourceID`; strategies are in `cratis-fundamentals-name-value` (where installed).
- A concept carries no personal-data or encryption marking of its own: classify the event field with a tag, or the type with `events.WithProtection` when registering the event type.
- Relational storage is automatic for nothing: only a UUID concept has SQL codecs, and only once forwarded.
- No codec for map keys written as embedded JSON. A struct that implements the text marshalling methods, such as `concepts.DateOnly`, works as an ordinary text map key, but a C# dictionary with an object key travels as a JSON object whose property names are the keys as JSON text, and Go Fundamentals has nothing that reads or writes that shape. In a contract a Go client reads or writes, expose a list of key and value pairs instead.

## Done when

- A test runs `concepts.Underlying` on each concept and gets recognized, the intended kind and no error; deliberately broken declarations fail with the expected reason.
- Text and JSON round trips produce canonical text, `CheckJSON` accepts the encoded bytes, and malformed input and JSON `null` fail without changing the target:

  ```go
  func TestCustomerIDRejectsNullWithoutChangingTheTarget(t *testing.T) {
	original, _ := ParseCustomerID("0f8fad5b-d9cb-469f-a165-70867728950e")
	id := original
	if err := json.Unmarshal([]byte("null"), &id); err == nil || id != original {
		t.Fatalf("null accepted or target changed: %v", id)
	}
  }
  ```

- Each domain rule has its own test, separate from recognition.
- Arc and Chronicle register every model and event type containing the concept at startup without errors.

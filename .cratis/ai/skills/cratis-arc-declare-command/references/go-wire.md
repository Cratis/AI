# Go: the JSON wire contract of commands, read models and results

Arc encodes and decodes every command, query argument body, read model and result with its own codec (`github.com/cratis/arc.go/serialization`), not `encoding/json` defaults. Declare plain structs and let the defaults apply; reach for the rest of this page only when a field must be nullable, tri-state, polymorphic or an enum that a .NET-style client sends by name.

## Defaults

| Aspect | Behaviour |
|---|---|
| Field name | An explicit `json:"name"` tag wins. Otherwise the first letter is lowercased, except that a name starting with two uppercase letters is left unchanged: `Units` becomes `units`, `ID` stays `ID`, `URLValue` stays `URLValue`. Tag such fields (`json:"id"`). |
| Hidden field | `json:"-"` or unexported. |
| Embedded struct | Exported fields are promoted to the outer object. |
| Output | Zero values are written. A nil pointer, slice or map property is omitted; a nil collection element is `null`. `omitempty` and `omitzero` in the `json` tag are honoured. |
| Input names | Matched exactly, case-sensitive. Unknown members are ignored. The same declared member twice is rejected (`*serialization.DuplicateMemberError`). |
| Input null | Rejected for a non-nullable scalar. Use a pointer or `serialization.Optional[T]`. |
| Numbers in `any` | Decoded as `json.Number` to keep integer precision. |
| Map keys | Strings only; another key type needs its own text codec. |
| Depth | 64 levels; cycles fail. |
| Timestamps | `time.Time` is RFC 3339 with offset, up to nine fractional digits. A .NET client keeps at most seven: compare timestamps at that precision. |
| IDs, dates, durations | `concepts.UUID`, `DateOnly`, `TimeOnly`, `TimeSpan` and domain concepts; see `cratis-fundamentals-concept`. |

A type with its own `MarshalJSON`/`UnmarshalJSON` or text codec owns its wire form, and then needs an explicit discovery schema (see `cratis-arc-host-application` where installed).

`serialization.Marshal(value)` and `serialization.Unmarshal(data, &target)` apply the same contract in application code, for example in a test or a handwritten client. `encoding/json` alone does not: it writes a missing `Optional` as `null` and ignores the naming rule.

## Missing, null and value

```go
type RenameDepot struct {
    DepotID string                         `json:"depotId" arc:"key"`
    Note    serialization.Optional[string] `json:"note"`
}

switch {
case !c.Note.IsPresent(): // member absent: leave the note unchanged
case c.Note.IsNull():     // explicit null: clear it
default:
    note, _ := c.Note.Value()
}
```

The zero `Optional` is missing and is omitted on output. Build values with `serialization.Some(v)` and `serialization.Null[T]()`. A plain pointer only distinguishes null-or-missing from a value.

## Enums

A named integer type is a number on the wire in both directions; nothing else is needed. Only when clients send an enum as its member name, several comma-separated names or a decimal string, opt a named `int32` type in:

```go
//arc:enum parse=int32
type Access int32

const (
    None  Access = 0
    Read  Access = 1
    Write Access = 4
)
```

`arc-gen` generates the parser and the type's `UnmarshalJSON`; do not write that method yourself. Without the generator, build `serialization.NewInt32Enum(map[string]Access{"Read": Read, ...})` once and call its `ParseJSON(data)` from `UnmarshalJSON`.

| Input | Result |
|---|---|
| `1` | Accepted only when a declared member has that value. |
| `"read"`, `"READ"` | Member name, any letter case. |
| `"Read, Write"` | Bitwise OR of the named members. |
| `"9"` | Any int32 decimal string, declared or not. |
| `null`, `"Unknown"`, `""`, a fraction, an undeclared number | Rejected with `serialization.ErrInvalidEnumValue`. |

Output is always the number, including values the parser would reject on input. Options on the directive: `members=Read:Reader` renames a member in generated TypeScript only (input still parses `Read`), `flags=true` marks a flags enum for the generated client, `name=` sets the public name. Regenerate the enum's package before its consumers. Query-string arguments and other integer widths are not covered, and an OpenAPI document cannot be generated for a contract containing such an enum.

## Polymorphic fields

For a field typed as an interface, declare every concrete type that can appear in it; an undeclared type under a declared interface fails to encode, and a named interface with no declarations cannot be decoded into. The wire object carries a `_derivedTypeId` member holding the type's UUID; do not declare a field with that name.

```go
type Notice interface{ notice() }

//arc:derived interface=Notice
type Ordinary struct{ Title string `json:"title"` }

//arc:derived id=1578f20a-cd63-456f-98aa-c97daf05d0fa base=Ordinary interface=Notice
type Urgent struct {
    Ordinary
    Priority int `json:"priority"`
}
```

- A declaration without `id` is the default: it is chosen when the payload has no discriminator. One default per interface.
- A declaration with `id` (a lowercase dashed UUID, fixed forever) must name its `base` model. An unknown ID in a payload is rejected.
- The interface must be named and have at least one method; the type is a named struct, or its pointer, without a custom codec.
- The generated `RegisterArtifacts` installs the declarations. By hand, call `serialization.RegisterDerivedTypes(serialization.DerivedDeclaration{Default: true, Base: reflect.TypeFor[Notice](), Type: reflect.TypeFor[Ordinary]()}, serialization.DerivedDeclaration{ID: "1578f20a-...", Base: reflect.TypeFor[Notice](), Type: reflect.TypeFor[Urgent]()})` once during composition. The registry is process-wide; a conflicting declaration fails without changing it.

## Check a model early

`serialization.ValidateType(reflect.TypeFor[RenameDepot]())` reports an unsupported shape without constructing a value: a concept without codecs, a non-string map key, an unsupported kind. Registration and the codec run the same check, so call it directly only to fail in a test before composition does.

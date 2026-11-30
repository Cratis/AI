# Type discovery in Go

Not supported in this SDK: a type universe and implementation sets. Go cannot enumerate the types that implement an interface at runtime. Instead, build the set in composition code and pass it to the consumer's constructor.

Names in the example are illustrative.

```go
type ExportFormat interface {
	CanHandle(mediaType string) bool
	Render(summary Summary) (string, error)
}

type Exporter struct {
	formats []ExportFormat
}

func NewExporter(formats []ExportFormat) *Exporter {
	return &Exporter{formats: formats}
}

exporter := NewExporter([]ExportFormat{NewCSVFormat(), NewJSONFormat()})
```

- Add each new implementation to that slice. It is the composition root that discovery replaces in C#.
- Dispatch works as in the skill: filter the slice by the contract's question, use exactly one match, return an error when there is none, and return an error on more than one.

Naming-convention binding and lifetime markers exist only in Arc's generated constructor service registrations (`arc-gen -bindings-config`). Lifetimes default to transient, the `//cratis:singleton`, `//cratis:scoped` and `//cratis:ignore-convention` directives go on the type's doc comment, and same-package `IFoo`/`Foo` matching is opt-in through `matchIFoo`. They bind one implementation per interface, not a set. See `cratis-arc-generate-proxies`.

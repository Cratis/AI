# Shared naming rules in Go

Edge case. Use `github.com/cratis/fundamentals.go/naming` when Go code must spell a property name or a stored model name exactly as a Cratis .NET service does, for example in hand-written wire or storage names that both runtimes read. Nothing applies it for you: it does not configure `encoding/json`, read struct tags or rename stored data. Prefer an explicit name in a struct tag when one is enough.

## Functions

| Function | Behavior | Examples |
| --- | --- | --- |
| `naming.CamelCase(name)` | Lowercases the first letter. Leaves the name unchanged when it is empty, does not start with an uppercase letter, or starts with two uppercase letters. | `Person` → `person`, `URLValue` → `URLValue`, `ID` → `ID` |
| `naming.PascalCase(name)` | Uppercases the first letter only. | `person_name` → `Person_name` |

Neither splits words, removes underscores or trims spaces. `CamelCase` is not the usual JSON camel casing, which turns `URLValue` into `urlValue` and `ID` into `id`.

## Policies

A `naming.Policy` has `GetPropertyName(name)` and `GetReadModelName(namespace, name)`. Pass the namespace as dot-separated text and the model name yourself; nothing is inferred from Go types, and no policy pluralizes.

| Policy | Property `Person` | Model `Person` in `Cratis.Models` |
| --- | --- | --- |
| `naming.Default{}` | `Person` | `Person` |
| `naming.CamelCasePolicy{}` | `person` | `person` |
| `naming.Namespaced{}` | `Person` | `cratis-models-Person` |

`naming.NewNamespaced(segmentsToSkip, separator, prefix, camelCase)` configures the namespaced policy:

```go
policy := naming.NewNamespaced(1, '/', "app:", true)
policy.GetReadModelName("Cratis.ReadModels.People", "Person") // app:readModels/people-person
policy.GetPropertyName("Person")                              // person
```

- `segmentsToSkip` drops leading namespace segments; `separator` joins the rest; `prefix` is added unchanged; `camelCase` applies `CamelCase` to property and model names.
- Namespace segments are always camel-cased.
- The separator before the model name is always `-`, also with another segment separator or an empty namespace (`-Person`).
- When a model has an explicit storage name, use that name unchanged and do not call the policy.
- For non-ASCII names, set explicit names on both sides; casing of arbitrary Unicode is not guaranteed identical across runtimes.

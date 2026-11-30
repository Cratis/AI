# Go: reject invalid command input

## Contents

- Default: require a field
- Portable rules for server and generated client
- Custom and shared rules
- Errors to react to
- Blocking and preflight
- Not supported in this SDK

## Default: require a field

On an already registered Arc command, use an exported wire field (names are illustrative):

```go
type Dispatch struct {
    Destination string `json:"destination" validate:"required"`
    Express bool `json:"express"`
    Units int `json:"units"`
}
```

No validator registration is needed. The separate root `required` pass rejects nil and blank strings, not supplied zero, false or a non-nil empty slice. Use pointers when omitted numeric or boolean input must differ from its zero value. Execute a blank destination through the pipeline: check the result, not just the Go error, for an invalid command naming `destination` and verify no write. Execute valid input and verify one write.

## Portable rules for server and generated client

For extractable checks, put a JSON array of descriptors in a `rules` struct tag. For example, replace the `Units` declaration with:

```go
Units int `json:"units" rules:"[{\"name\":\"greaterThan\",\"arguments\":[0],\"message\":\"Specify a positive quantity.\"}]"`
```

Use the generated `RegisterArtifacts` registration, which attaches the compiled portable validator; generated TypeScript can project the static rules. For manual command registration, compile `v, err := validation.NewPortable[Dispatch]()` at setup, return the construction error if any, then include `commands.WithValidator[Dispatch](v)` among the command options. The graph alone does not execute `rules`. Packages here are under `github.com/cratis/arc.go`.

Each example below is a descriptor's `name` and its `arguments` array (omit the array for no arguments). Every descriptor needs an explicit client-safe `message`.

| Name | Example arguments | Check |
|---|---|---|
| `notNull` | — | Value present, even if empty. |
| `notEmpty` | — | Present, nonblank string or nonempty array/slice; does not reject zero or false. |
| `minLength` | `[2]` | String at least this long. |
| `maxLength` | `[40]` | String no longer than this. |
| `length` | `[2,40]` | String between inclusive bounds. |
| `emailAddress` | — | Basic email syntax. |
| `phone` | — | Telephone character check, not a dialability check. |
| `url` | — | Basic HTTP(S) prefix and content check. |
| `matches` | `["[A-Z]{2}"]` | Contains a match; use the portable ASCII literal/class/quantifier subset, not anchors, escapes or groups. |
| `greaterThan` / `greaterThanOrEqual` | `[0]` | Numeric exclusive / inclusive minimum. |
| `lessThan` / `lessThanOrEqual` | `[50]` | Numeric exclusive / inclusive maximum. |

Absent values skip non-presence rules. Format and pattern checks accept an empty string; add `notEmpty` for mandatory input. Length counts UTF-16 code units. Bounds must be finite safe numbers; lengths are nonnegative integers in ascending range order. Invalid descriptors fail construction. `property`, if supplied, must match the wire field. `severity` defaults to Error; `source` defaults to `explicit`. `optional` and `concept` are descriptor metadata, not conditions in the Go executor. `serverOnly:true` is rejected here: attach a Go validator instead.

## Custom and shared rules

Put conditional or cross-field logic on the model; use the receiver in the registered type's method set (a value registration does not synthesize pointer methods):

```go
func (d Dispatch) Validate(ctx context.Context) ([]validation.Result, error) {
    if d.Express && d.Units > 10 {
        detail := "expressLimit"
        return []validation.Result{{Severity: validation.Error, Members: []string{"units"},
            Message: "Split this express shipment.", State: map[string]int{"maximum": 10}, ReasonDetail: &detail}}, nil
    }
    return nil, nil
}
```

`Reason` defaults to `validation.Rule` on the wire; nil `Members` denotes a command-wide finding. Never put secrets in messages, detail or state. Branch on known reasons (`Rule`, `MalformedRequest`, `DependencyUnavailable`, `ValidatorFailed`, `ConcurrencyViolation`, `ConstraintViolation`), with a fallback for unknown strings. Return findings for expected refusals, an error for a fault; unexpected validator faults produce safe validator-failed feedback. Propagate cancellation. For request-aware checks use `op, ok := commands.ContextFrom(ctx)`; when present read `op.Tenant()`, `op.Principal()` or `op.Values().Get("region")`. Do not treat a tenant as authorization.

- **Command-specific callback:** wrap a `func(context.Context, Dispatch) ([]validation.Result, error)` with `validation.ValidatorFunc[Dispatch](check)` and pass it to `commands.WithValidator[Dispatch]`. Callbacks are additive, in registration order, after model validation. For a dependency use `commands.WithScopedValidator[Dispatch](factory, key)`; the factory takes `(context.Context, *execution.Scope)` and returns `(validation.Validator[Dispatch], error)`. Declare required DI keys for build-time checking. Activate per request after authorization; pass `ctx` to I/O.
- **Shared nested model:** `validation.Register[Address](builder.Validators(), addressRules)` attaches one concurrency-safe `validation.Validator[Address]` to the exact type. For scoped dependencies use `validation.RegisterScoped[Address](builder.Validators(), factory, key)`. With a standalone `validation.Registry`, call `Build()` and pass the graph as `commands.PipelineOptions.Validation`. A nil graph still runs model methods and root tags.
- **Concept:** use `validation.RegisterConcept[Zone](builder.Validators(), zoneRules)` or `validation.RegisterScopedConcept[Zone](builder.Validators(), factory, key)`. A concept is a leaf; failures belong to its owning field, not its internal value. One ordinary **or** concept registration per exact type. In generated composition mark the validator struct (or scoped constructor) `//arc:validator`, adding `concept=true` for a concept.
- **Child rules:** the graph visits exported fields and array/slice elements automatically, not map entries. Paths use wire names without collection indices. Shared pointers are visited once; traversal is bounded to 64 levels. For map entries or indexed attribution iterate explicitly in a parent validator.
- **Exclusions:** `validate:"skipConcept"` suppresses only the immediate child's registered concept check, not model methods. `commands.WithoutModelValidation[Dispatch]()` skips graph, model methods and required tags, but not explicitly attached validators.

### Reuse a third-party struct validator

Edge case: for format, length and nested-item rules from a library such as `github.com/go-playground/validator/v10`, adapt its failures into Arc findings inside a command-specific callback. Arc owns the `validate` and `rules` struct tags and rejects an unknown `validate` rule at registration, so give the library its own tag:

```go
rules := validator.New(validator.WithRequiredStructEnabled())
rules.SetTagName("playground") // Email string `json:"email" validate:"required" playground:"email"`

check := validation.ValidatorFunc[OpenAccount](func(ctx context.Context, c OpenAccount) ([]validation.Result, error) {
    err := rules.StructCtx(ctx, c)
    var failures validator.ValidationErrors
    if !errors.As(err, &failures) { return nil, err } // nil, or a fault
    results := make([]validation.Result, 0, len(failures))
    for _, f := range failures {
        rule := f.Tag()
        results = append(results, validation.Result{Severity: validation.Error,
            Message: f.Field() + " does not satisfy " + rule + ".", Members: []string{f.Field()}, ReasonDetail: &rule})
    }
    return results, nil
})
```

Make `f.Field()` return the wire name by registering `rules.RegisterTagNameFunc` to return the field's `json` name (or `serialization.CamelCase(field.Name)` when untagged). For a nested or indexed member use `f.Namespace()` without its leading type name (for example `labels[1].value`). Create the configured validator once at setup and reuse it. Pass `check` to `commands.WithValidator[OpenAccount]`; a query takes the same callback through `queries.WithValidator`. Such rules are not projected into generated clients.

## Errors to react to

| `errors.Is` / `errors.As` target | Meaning |
|---|---|
| `validation.ErrRejected` | An application rejection built with `validation.Reject(results...)`; return it from a handler or scope to fail with those findings. |
| `validation.ErrValidatorFailed` (`*validation.InvocationError`) | A validator returned an error or panicked. The client gets one safe `validatorFailed` finding; `Cause` is for server logs. |
| `validation.ErrInvalidRegistration`, `ErrDuplicate` | A validator registration is wrong or repeated for one exact type; setup fails. |
| `validation.ErrInvalidValidator` | A nil validator callback or nil context was supplied. |
| `validation.ErrFrozen` | A validator was registered after `Build`. |
| `validation.ErrGraphDepth` | The input nests deeper than 64 levels. |
| `validation.ErrInvalidSeverity` | A severity outside 0-3 was configured. |

## Blocking and preflight

Input findings default to blocking only at Error. `Unknown`, `Information`, `Warning`, `Error` have numeric values 0–3. For a trusted caller pass `allowed := validation.Information` and `commands.ExecuteOptions{AllowedSeverity: &allowed}` to `Execute` or `Validate`: only findings strictly above the allowance survive. With `commands.WithBlockOnValidationSeverity[Dispatch](validation.Warning)`, Warning and higher always block, as does Unknown; callers can tighten but not relax the floor. Tolerated input findings disappear. These thresholds do not filter returned handler controls.

HTTP ingress accepts one decimal `X-Allowed-Severity` in 0–3, caps Error at Warning and ignores malformed or repeated values. Use `result, err := pipeline.Validate(ctx, command)` or POST the same body to the command's `/validate` suffix for preflight without handling. Inspect `err` and `result.IsSuccess()`; execute rechecks independently.

## Not supported in this SDK

- No built-in empty-only, null-only, equality, inequality, credit-card or digit-limit portable rules. Write a Go predicate. For inclusive/exclusive numeric ranges combine the corresponding two comparisons.
- No fluent conditional, async, per-element, operation-specific or explicit-at-site concept DSL. Use `if` (or its inverse) and context-aware calls in a model method or scoped validator; attach a command-only callback to limit applicability. Handwritten predicates, dependency reads and root `required` tags are not portable `rules` descriptors.
- No general per-edge validation traversal opt-out; use a separate input shape or deliberately replace graph validation for the command. No configurable HTTP allowance cap/disable switch in the endpoint; strip the header at trusted ingress or enforce a command floor.
- No protected decision reads from validators. A scoped lookup is advisory: verify existence and ownership, not just the returned value. For a decision that must survive a competing write, use protected preparation and provider completion (`cratis-chronicle-protect-decision`); protected command registration requires model validation off and refuses attached validators.

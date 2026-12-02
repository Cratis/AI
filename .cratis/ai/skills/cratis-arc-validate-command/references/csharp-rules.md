# C#: declaring server validation rules

Use one `CommandValidator<T>` for operation-specific checks. Import `Cratis.Arc.Commands`, `Cratis.Arc.Validation` and `FluentValidation`. Names below are illustrative. The table cells are alternative suffixes for a compatible `RuleFor(x => x.Member)`; do not combine contradictory requirements.

| Requirement | Rule suffix examples |
| --- | --- |
| Presence | `.NotNull()` rejects absence; `.NotEmpty()` also rejects whitespace strings, empty collections and default values. |
| Forbid a value | `.Null()` requires absence; `.Empty()` accepts null or an empty/default value. |
| String length | `.MinimumLength(2)`, `.MaximumLength(40)`, `.Length(2, 40)` (inclusive), `.Length(6)` (exact). Add a presence rule if null is invalid. |
| Format | `.EmailAddress()`, `.Matches("^[A-Z]{2}$")`, `.CreditCard()`; syntax is not verification of an inbox or account. |
| Equality | `.Equal("AIR")`, `.NotEqual("HOLD")`. |
| Numeric bounds | `.GreaterThan(0)`, `.GreaterThanOrEqualTo(1)`, `.LessThan(100)`, `.LessThanOrEqualTo(99)`. |
| Range | `.InclusiveBetween(1, 99)` allows the endpoints; `.ExclusiveBetween(0, 100)` excludes them. |
| Decimal digits | `.PrecisionScale(7, 2, true)` allows up to five integer and two fractional digits, ignoring trailing fractional zeros. |
| Cross-field | `RuleFor(x => x.End).Must((x, end) => end > x.Start)` attaches the refusal to `end`. |

For declarative metadata use `System.ComponentModel.DataAnnotations`. On positional records target the generated property, e.g. `[property: Required, StringLength(40, MinimumLength = 2)] string Destination`. Other independent property examples: `[MinLength(2)]`, `[MaxLength(40)]`, `[Range(1, 99)]`, `[RegularExpression("[A-Z]{2}")]`, `[EmailAddress]`, `[Phone]`, `[Url]`, `[CreditCard]`. A custom `ValidationAttribute` runs server-side. On a command implementing `IValidatableObject`, `Validate` runs after successful member and type attribute checks. Do not assume all server rules project: simple unconditional literal rules and recognized annotations can generate proxy metadata, not arbitrary server logic. See `cratis-arc-generate-proxies` for extractable families.

## Shared rules and conditions

- A `DiscoverableValidator<Parcel>` checks a `Parcel` encountered in the command graph, including collection elements. The automatic walk carries the collection path without adding an index. Where indexed feedback matters, define `RuleForEach(x => x.Parcels).ChildRules(parcel => parcel.RuleFor(p => p.Weight).GreaterThan(0))`. For a reusable explicit child validator use `RuleFor(x => x.Parcel).SetValidator(new ParcelRules())`; don't also auto-discover the same checks.
- Put a `ConceptValidator<DestinationCode>` beside the concept for global checks. In command rules select the concept itself: `RuleFor(x => x.DestinationCode).Length(3)` applies to the underlying string and reports the owner. Do not dereference a potentially absent concept. For an exception to its global rule use `RuleFor(x => x.DestinationCode).IgnoreConceptRules().MaximumLength(8)`; other members remain validated.
- For opt-in only, derive `DomesticCodeRules : ExplicitConceptValidator<DestinationCode>` and declare concept rules there. To attach it to the concept object rather than its unwrapped string, use the FluentValidation selector in the command validator constructor: `((AbstractValidator<ScheduleDelivery>)this).RuleFor(x => x.DestinationCode).SetValidator(new DomesticCodeRules())`.
- `RuleFor(x => x.Gate).NotEmpty().When(x => x.IsPickup)` and `.Unless(x => x.IsVirtual)` condition the preceding chain. Pass `ApplyConditionTo.CurrentValidator` as the second argument to condition only the last check. For shared inputs use `.WhenCommand()` or `.WhenQuery()` after a rule (same optional scope); group rules with `WhenCommand(() => { ... })` or `WhenQuery(() => { ... })`.

## Request-scoped checks

Inject application services through the discoverable validator constructor, not static fields. In the constructor, for example:

```csharp
RuleFor(x => x.Slot).MustAsync(async (_, slot, context, cancellation) =>
    await slots.IsAvailable(context.GetTenant(), slot, cancellation))
    .WithMessage("Choose an available slot")
    .WithState(new { code = "slotTaken" })
    .WithSeverity(ValidationResultSeverity.Error);
```

Use `context.GetCausedBy()` for the operation's causing identity and `context.IsSystem()` for the trusted system actor. These accessors, including `GetTenant()`, need a live Arc operation snapshot. For request-provided values use `context.ValuesAs<RoutingInputs>()`, `context.Values().region`, or `context.ProvidedValues()` for the typed values container. Outside the pipeline provided values are absent. A service outage is not evidence that a slot is taken: don't catch dependency faults and turn them into a failed predicate. A successful availability check alone does not reserve anything.

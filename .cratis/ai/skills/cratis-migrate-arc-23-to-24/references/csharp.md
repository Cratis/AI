# Move availability to the Arc engine and to types

Prerequisite: a project references `Cratis.Arc.Availability` and the packages are on the latest Arc 24 release.

## Move to the Arc namespaces

Replace the namespaces. The type names are unchanged except for the last row.

| Before | After |
| --- | --- |
| `Cratis.Choreography.Availability` | `Cratis.Arc.Availability` |
| `Cratis.Choreography.Availability.Audiences` | `Cratis.Arc.Availability.Audiences` |
| `Cratis.Choreography.Availability.Context` | `Cratis.Arc.Availability.Context` |
| `Cratis.Choreography.Availability.Context.Providers` | `Cratis.Arc.Availability.Context.Providers` |
| `ChoreographyContextValueSource` | `AvailabilityContextValueSource` |

Remove a `Cratis.Choreography` package reference that existed only for availability. Keep it, at 2.11.0 or later, when the host uses state machines, jobs, workflows or workers.

Observe: the project compiles, with obsolete warnings for the string forms.

The existing registration keeps working after the namespace change:

```csharp
services.AddSingleton<IAudienceSource>(new InMemoryAudienceSource());
services.AddSingleton<IDeclaredAudiences>(new DeclaredAudiences("Plus", "Preview"));
services.AddSingleton(new AvailabilityCatalog());
services.AddSingleton(new ContextValueCatalog());
services.AddArcAvailability(options => options.GateNamespace("Fleet.DataQuality", AvailabilityExpression.For("Plus")));
```

## Declare availability with types

Each string form becomes a type or an attribute that names a type.

| Before | After |
| --- | --- |
| `[AvailableFor("Plus", "Preview")]` | `[AvailableFor<Plus, Preview>]`, with `public class Plus : Audience;` |
| `[AvailableWith("DataQuality")]` | `[Available<DataQuality>]`, with `public class DataQuality : AvailabilityBlock` |
| `AvailabilityExpression.For`, `With`, `When`, `AllOf`, `AnyOf` | `For<T>()`, `With<T>()`, `When`, `&` and `\|` in an `AvailabilityBlock` |
| `AvailabilityCatalog` and `AvailabilityDefinition` | an `AvailabilityBlock` type, which the catalog is built from |
| `options.GateNamespace("Fleet.DataQuality", expression)` | `[AvailableFor<Plus>] public class Feature : AvailabilityScope;` in that namespace |
| `ContextValueCatalog.Declare(...)` with a `ReadModelContextValueProvider` | `[ProvideContext<Vessel>(...)]` |
| `DeclaredAudiences` | audience types, which are discovered |

```csharp
using Cratis.Arc.Availability;

public class Plus : Audience;

public class Preview : Audience;

public class DataQuality : AvailabilityBlock
{
    protected override IReadOnlyList<AvailabilityTerm> Lines =>
    [
        For<Plus>(),
        When.On<Vessel>(_ => _.HasReported).IsTrue()
    ];
}

[Command]
[AvailableFor<Plus, Preview>]
public record ResetScore(VesselId Vessel);

[Available<DataQuality>]
public class Feature : AvailabilityScope;
```

Rules that decide whether the result behaves as before:

- **The type name is the name.** An audience is known by the name of its type, and a block by the name of its type. Name each type exactly as the string it replaces, including letter case, because the grants your `IAudienceSource` returns are matched by that name. A name that is not a valid C# type name cannot become a type: keep its string form and suppress the warning at that place, or rename the audience in the stored grants first.
- **One attribute is one line, and every line must hold.** `[AvailableFor<Plus, Preview>]` is open to either audience, as `[AvailableFor("Plus", "Preview")]` was. `[AvailableFor<Plus>, AvailableFor<Preview>]` needs both. One attribute takes up to three audiences; use a block for more.
- **All the lines of a block hold.** Use `|` inside one line for alternatives of the same form. Different forms combined with `&` are separate lines.
- **A scope marker gates its namespace and the namespaces beneath it**, as `GateNamespace` did. Put the marker type in the namespace the string named.
- **A provided read model is named by its type in camelCase.** `[ProvideContext<Vessel>(nameof(Vessel.VesselByKey), "arguments.vesselId")]` provides `vessel` for the namespace of the type that carries the attribute. Conditions that read a value declared under another name have to read the new name. The host registers an `IReadModelQuery` that executes the query; without one the host fails when the context values are first built.

Then remove the registrations of `IDeclaredAudiences`, `AvailabilityCatalog` and `ContextValueCatalog`. Arc builds them from the types only when the host has not registered its own, so a registration left in place hides every audience and block that is declared as a type. Keep the `IAudienceSource` over your own storage.

```csharp
builder.AddCratisArc(configureBuilder: arc => arc
    .WithAvailability());
```

`WithAvailability` takes the same two callbacks as `AddArcAvailability`, which a host without an Arc builder keeps calling.

Observe: the project builds with warnings as errors, and the host starts.

- The host stops at startup with `UndefinedAvailabilityException` or `CircularAvailabilityException`: a block uses `With<T>()` or `AvailabilityExpression.With("...")` on a block that is not in the catalog, or blocks build on each other in a cycle. Define the missing block, or remove the hand-registered `AvailabilityCatalog` that hides the typed blocks.
- A gated part is refused for a caller who holds the audience: the audience type is named differently from the stored grant, or a hand-registered `IDeclaredAudiences` does not list it.
- A value from `ContextValueCatalog.Declare` behaves differently: a part now runs in the scope made of the segments of its namespace, so a declaration whose scope path is the start of that namespace now applies to it, and the nearest one wins. Set `options.ScopeFor = _ => ContextScope.Application` to keep the previous behavior, or move the declaration to `[ProvideContext<T>]`.
- A `switch` over `AvailabilityVerdict` needs a case for `Suspended`. Code that used `IAvailabilityGate.IsGated` to find the gated parts reads `IAvailabilityGate.GatedParts` instead.

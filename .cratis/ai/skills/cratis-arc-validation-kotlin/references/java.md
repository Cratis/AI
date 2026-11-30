# Java: validate command inputs and query arguments

## Contents

- Prerequisites
- Shared member rules
- Query arguments
- Constraint annotations
- Server-only validators
- Concepts and exclusions
- Findings, severity and preflight
- Diagnose a missing rule
- Not supported in this SDK

## Prerequisites

Start from an Arc Spring Boot application. A Java application still applies the Kotlin and KSP Gradle plugins, because Arc generates adapters for Java declarations. Names in the examples are illustrative.

Apply the `io.cratis.arc` Gradle plugin, which supplies the Arc library, the compiler plugin and the dependency index that shared rules need. Give the module an identity and a proxy output directory; without the directory no client is generated. Run the build on a full JDK 17 or 21: the compiler step that extracts shared rules needs the JDK's compiler module.

```kotlin
cratisArc {
    moduleName.set("Shipping")
    proxies {
        outputDirectory.set(layout.buildDirectory.dir("generated/arc-proxies"))
    }
}
```

## Shared member rules

Put the validator next to its model as a public final top-level class. No bean or registration is needed.

```java
import io.cratis.arc.validation.FluentModelValidator;

public record Parcel(Double weight, String label) { }

@Command
public record Dispatch(String destination, String contactEmail, List<Parcel> parcels) {
    public void handle() { /* ship */ }
}

public final class DispatchRules extends FluentModelValidator<Dispatch> {
    public DispatchRules() {
        super(Dispatch.class);
        ruleFor("destination").notEmpty().withMessage("Supply a destination.").maxLength(80);
        ruleFor("contactEmail").notNull().emailAddress();
        ruleFor("parcels").notEmpty();
    }
}

public final class ParcelRules extends FluentModelValidator<Parcel> {
    public ParcelRules() {
        super(Parcel.class);
        ruleFor("weight").notNull().greaterThan(0).lessThanOrEqual(50);
        ruleFor("label").matches("^[A-Z]{3}-\\d{4}$");
    }
}
```

- The constructor contains `super(Model.class)` followed only by `ruleFor("member")` chains with literal arguments. No fields, helpers, extra constructors, local variables, branches or computed arguments.
- A member is a record component, a public instance field or a bean getter that returns the field unchanged (`return this.name`). A transforming accessor is rejected.
- `ParcelRules` applies to every present element of `parcels` without `@Valid`; the finding is reported at `parcels[0].weight`.
- `new DispatchRules().validate(dispatch)` evaluates only that declaration's own member rules, returning relative members such as `destination`. Use it in a unit check; it runs no pipeline and does not descend into `parcels`.

Observe: as an authenticated caller, `POST <command route>` with a blank destination returns `isSuccess: false` and a `validationResults` entry with message `Supply a destination.` and `members: ["destination"]`, and the handler does not run. An unauthenticated request is refused before validation unless the command is `@AllowAnonymous`. The regenerated client reports the same finding before sending.

## Query arguments

A model argument with shared rules needs the QUERY transport, which the build and the host enable by default; annotate the query method with `@QueryHttpMethod(QueryHttpMethodType.QUERY)` from `io.cratis.arc.queries`. If a project has turned it off, turn it back on in both places together, `cratisArc { endpoints { enableQueryHttpMethod.set(true) } }` and `cratis.arc.endpoints.enable-query-http-method=true`, because startup rejects a mismatch. The request body is an envelope such as `{"arguments":{"filter":{"destination":""}}}`; a supplied object is validated before invocation and reported at `filter.destination`, while an explicit null creates no node.

For a rule that spans arguments or needs services, implement `BlockingQueryValidator` and publish it through its adapter. Arc collects only `QueryValidator` beans, so the blocking class alone never runs.

```java
public final class DispatchSearchWindow implements BlockingQueryValidator {
    @Override
    public FullyQualifiedQueryName getQueryName() {
        return new FullyQualifiedQueryName("com.example.shipping.DispatchSummary.between");
    }

    @Override
    public List<ValidationResult> validate(QueryRequest request, QueryContext context) {
        var arguments = request.getArguments();
        return arguments.containsKey("from") && !arguments.containsKey("to")
            ? List.of(ValidationResult.error("Supply an end date with a start date.", List.of("to")))
            : List.of();
    }
}

@Configuration
class QueryValidation {
    @Bean
    QueryValidator dispatchSearchWindow() {
        return new BlockingQueryValidatorAdapter(new DispatchSearchWindow());
    }
}
```

The name is the read model's qualified class name plus the query method. Returning null from `getQueryName` applies the validator to every query. The arguments map holds only supplied arguments, so `containsKey` separates omission from an explicit null.

## Constraint annotations

Add a Jakarta provider such as `spring-boot-starter-validation`; Arc then validates commands and supplied query arguments with the host's validator. Annotate record components or fields, and cascade into nested models with `@Valid`.

```java
public record Parcel(
    @NotNull @Positive @Max(50) Double weight,
    @Pattern(regexp = "^[A-Z]{3}-\\d{4}$") String label,
    @Phone String contactPhone) { }

@Command
public record Dispatch(
    @NotBlank @Size(max = 80) String destination,
    @Valid List<Parcel> parcels) {
    public void handle() { /* ship */ }
}
```

Annotations and shared rules on one member conjoin, so do not duplicate a check in both forms.

## Server-only validators

Implement the blocking interface from `io.cratis.arc.java`, or the `Async…` variant returning a `CompletionStage`, and publish the adapter as the bean. `@Order` on the factory method controls sequence. Return an empty list for acceptable input, never null.

```java
public final class DispatchCapacity implements BlockingCommandValidator<Dispatch> {
    private final DepotDirectory depots;

    public DispatchCapacity(DepotDirectory depots) { this.depots = depots; }

    @Override
    public Class<Dispatch> getCommandType() { return Dispatch.class; }

    @Override
    public List<ValidationResult> validate(Dispatch command, CommandContext context) {
        var depot = depots.find(context.getTenantId(), command.destination());
        if (depot == null) return List.of(ValidationResult.error("Unknown depot.", List.of("destination")));
        return depot.accepting()
            ? List.of()
            : List.of(ValidationResult.warning("The depot is near capacity.", List.of("destination")));
    }
}

public final class ParcelLabelling implements BlockingModelValidator<Parcel> {
    @Override
    public Class<Parcel> getModelType() { return Parcel.class; }

    @Override
    public List<ValidationResult> validate(Parcel model, ModelValidationContext context) {
        return context.getQueryContext() == null && model.label() == null && model.weight() != null && model.weight() > 20
            ? List.of(ValidationResult.error("Heavy parcels need a label.", List.of("label")))
            : List.of();
    }
}

@Configuration
class DispatchValidation {
    @Bean
    CommandValidator<Dispatch> dispatchCapacity(DepotDirectory depots) {
        return new BlockingCommandValidatorAdapter<>(new DispatchCapacity(depots));
    }

    @Bean
    ModelValidator<Parcel> parcelLabelling() {
        return new BlockingModelValidatorAdapter<>(new ParcelLabelling());
    }
}
```

| Rule kind | Blocking | Asynchronous | Bean type to publish |
| --- | --- | --- | --- |
| Command | `BlockingCommandValidator` | `AsyncCommandValidator` | `CommandValidator` |
| Query | `BlockingQueryValidator` | `AsyncQueryValidator` | `QueryValidator` |
| Model | `BlockingModelValidator` | `AsyncModelValidator` | `ModelValidator` |
| Filter | `BlockingCommandFilter`, `BlockingQueryFilter` | `AsyncCommandFilter`, `AsyncQueryFilter` | `CommandFilter`, `QueryFilter` |

Each adapter is named after its interface with an `Adapter` suffix. A `ModelValidator` matches the exact runtime class wherever it occurs. Return members relative to the node (`label`); Arc prefixes the path. Read `context.getMemberPath()` instead of hard-coding where the model sits, and do not retain the context after the call.

For a policy across many artifacts, publish a filter through its adapter and return a successful result for artifacts the policy does not concern. `BlockingAuthorizationCommandFilter` and `AsyncAuthorizationCommandFilter`, with their query counterparts and adapters, run before all other filters. The built-in validation filters carry no explicit order, so a command gate that must never be waived needs `@Order` below `Ordered.LOWEST_PRECEDENCE` on its factory method to run before them: a command filter that returns any finding, even a warning that is then dropped, stops every later command filter. A complete command filter is shown in `cratis-arc-declare-command`; access filters belong in `cratis-arc-authorize-request`.

## Concepts and exclusions

A concept validator is synchronous and needs no adapter.

```java
@Component
public final class DepotCodeRules implements FundamentalsConceptValidator<DepotCode> {
    @Override
    public Class<DepotCode> getConceptType() { return DepotCode.class; }

    @Override
    public List<ValidationResult> validate(DepotCode concept) {
        return concept.value().isBlank() ? List.of(ValidationResult.error("Supply a depot code.")) : List.of();
    }
}

@Configuration
class ValidationExclusions {
    @Bean
    ConceptValidationExclusion importedDepotCode() {
        return new ConceptValidationExclusion(ImportedDispatch.class, "depot");
    }

    @Bean
    Validator arcAwareValidator(ValidatorFactory applicationValidatorFactory) {
        return IgnoreValidationValidator.fromFactory(applicationValidatorFactory);
    }
}

public record ImportedDispatch(DepotCode depot, @IgnoreValidation LegacyPayload legacy) { }
```

- The concept rule runs for every `DepotCode` in a command or supplied query argument, with the finding at the owning member. `ConceptValidator` has the same shape for concepts on Arc's deprecated concept interface.
- The exclusion names one direct record component or public instance field, typed as a concept, of that exact runtime owner class; an inherited public field qualifies. Registering a base class does not cover its subclasses, and a dotted path or collection element does not match.
- `@IgnoreValidation` goes on a record component, instance field or bean getter. It has no class, constructor-parameter, setter or query-parameter form.
- Declare the `arcAwareValidator` bean only when the application owns a custom Jakarta factory; keep that factory alive.

## Findings, severity and preflight

`ValidationResult.information`, `.warning` and `.error` take a message and optionally members, state, reason and reason detail, in that order. Set the reason detail to a stable code the client can branch on.

```java
@Command
@TreatWarningsAsErrors
public record CloseManifest(String manifest) { public void handle() { } }

@Command
@AllowCallerValidationSeverity(maximum = ValidationResultSeverity.Error)
public record PreviewImport(String source) { public void handle() { } }

public final class ManifestLocked extends RuntimeException implements ValidationFailure {
    private final List<ValidationResult> validationResults;

    public ManifestLocked(List<ValidationResult> validationResults) {
        super("manifest locked");
        this.validationResults = validationResults;
    }

    @Override
    public List<ValidationResult> getValidationResults() { return validationResults; }
}
```

- `POST <command route>/validate` returns the same findings without invoking `handle`.
- Without the header only errors block and nonblocking findings are dropped. To show warnings, a caller sends `X-Allowed-Severity: Information` (they then block and are returned) and resends without it once the user accepts. `PreviewImport` lets a caller send `Error` to proceed past errors; `CloseManifest` blocks on warnings whatever the caller sends, header or not. Both annotations also govern queries: put them on the read model (`@TreatWarningsAsErrors` may also go on the query function). Set `cratis.arc.command.ignore-caller-allowed-severity=true` when no client needs the header.
- Throwing `ManifestLocked` from `handle` yields all its findings, whatever their severity, instead of an exception result; the exception message is not sent. Thrown from a command filter, its findings pass through the threshold like any other.
- In process, `new BlockingCommandPipeline(pipeline).validate(command, options)`, or `validate` on `AsyncCommandPipeline`, runs the same preflight; pass the threshold as `new CommandExecutionOptions(correlationId, principal, resolver, null, null, ValidationResultSeverity.Information)`. `QueryExecutionOptions` takes the same `allowedValidationSeverity`. The value is used as is, without the host cap or the two annotations above. Build the options as shown in `cratis-arc-invoke-command`.
- A child run with `CommandExecutionOptions.nested(parentContext)` inherits the parent's threshold. If the child is rejected, fails or is cancelled, the root becomes rollback-only and fails as well.

## Diagnose a missing rule

Read the failing task first; the stage tells what to correct.

- **Dependency extraction, before the compiler plugin runs:** an uncoded Gradle error about missing, unindexed or conflicting declarations. Rebuild the producing library and keep it on both compile and runtime classpaths (`implementation` or `api`, never `compileOnly` or `runtimeOnly` alone).
- **`ARCKSP0308`:** the declaration body is outside the restricted grammar. Reduce it to direct literal chains.
- **`ARCKSP0309`:** unsupported member, rule or bound, a contradiction, a computed accessor or a non-portable pattern. Use an unchanged source-declared member and supported literals, or move the rule to a server-only validator.
- **`ARCKSP0310`:** the dependency index or parser is unavailable. Use the Arc Gradle plugin rather than hand-wired processor arguments, and run the build on a full JDK, not a JRE.
- **`ARCKSP0311`:** `@IgnoreValidation` is on an unsupported or ambiguous target. Move it to a supported member.
- **`ARCKSP0301`:** a mapped constraint carries groups or payload, or a constraint sits directly on a static query-method parameter. Remove them or keep the rule server-only.
- **`ARCVALIDATION_GRAPH` at proxy generation:** unsupported shared graph or query transport. Use a concrete final acyclic graph and the QUERY transport, or server-only rules.
- **Startup or registration failure:** runtime rules disagree with compiler metadata, or a shared validator was registered as a bean without its generated contribution. Remove the manual bean and regenerate.
- **Server rejects but the client shows nothing:** set the proxy output directory and regenerate proxies; an unset directory skips generation.

## Not supported in this SDK

- Constraints directly on query-method parameters and default query arguments: put the rules on a `@Valid` argument model or in a `QueryValidator`.
- Custom predicates, conditions, cross-member rules and warning or information severity in shared rules: write a server-only validator.
- Dotted or indexed member selectors: declare a validator for the child model.
- A shared card-number rule (`creditCard()` throws): annotate with `@CreditCard`, which the server enforces and the generated client omits, or check it in a server-only validator.
- Shared rules on inherited, polymorphic, cyclic or map-held models: use server-only validators.
- `ValidationFailure` conversion for queries: validate with a `QueryValidator` before invocation.

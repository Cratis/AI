# Java: declare a model-bound Arc command

## Contents

- The default: a command record with `handle`
- Dependencies
- Prepare values with `provide`
- What `handle` may return
- Command key and current state
- Consume a returned value on the server
- Return Chronicle events
- Failures to recognise
- Policy and pipeline extensions
- Not supported in this SDK

Apply the Java, Spring Boot and `io.cratis.arc` Gradle plugins; resolve plugins and dependencies from Maven Central. Set `cratisArc.moduleName` and `dependencyVersion` for the module and include `io.cratis:arc-spring-boot-starter` and `org.springframework.boot:spring-boot-starter-webmvc`. The Arc plugin wires Kotlin/JVM and KSP: the generated handler is Kotlin even in an all-Java application. No controller or component annotation is needed on the record. The ticket names are illustrative: the application's own domain language replaces them.

## The default: a command record with `handle`

```java
import io.cratis.arc.artifacts.Command;

@Command
public record OpenTicket(TicketSubject subject) {
    public TicketOpened handle(TicketRepository tickets) {
        var ticket = tickets.open(subject);
        return new TicketOpened(ticket.id());
    }
}
```

`handle` is a public instance method returning `void`, a value, or a `CompletionStage`. Record components are the request body. The command accepts `POST` with a JSON body on a conventional route (configured prefix, package segments, kebab-cased name); `POST <route>/validate` is the validate-only sibling.

Document record components with Javadoc `@param`; declare constraints on the component (e.g. `@NotBlank String subject`) for preflight, and mark nullable inputs explicitly. A record has no Kotlin-style constructor defaults. Keep sequence elements non-null. Do not expose dependencies as components. Enums travel as integers (the ordinal, unless the enum implements `ArcEnum`), an interface-typed component needs `@DerivedType` on every implementation, and a `Map` needs `String` keys; the wire-types reference of the proxy generation skill has the full rules.

By default the route starts with `/api`, skips no package segments and includes the command name. To drop a package prefix, for example, set `cratisArc.endpoints.segmentsToSkip.set(2)` in Gradle and `cratis.arc.endpoints.segments-to-skip-for-route=2` on the host. Keep `routePrefix` and `includeCommandNames` aligned with the host's `route-prefix` and `include-command-name-in-route` under the same prefix too.

## Dependencies

Use ordinary typed parameters, not request fields. Resolution checks coroutine infrastructure (`Job` or `CoroutineContext`), the first remaining assignable provided value, an owned read model, then Spring. `@FromServices` is unnecessary for command collaborators. An `Optional<T>` parameter first consumes a matching provided value, then represents a missing owned read model as `Optional.empty()`, and otherwise resolves an ordinary Spring `T`. Raw, wildcard, nested and nullable `Optional` signatures are rejected.

## Prepare values with `provide`

`provide` runs after authorization and validation and before `handle`; the validate route never invokes it.

```java
@Command
public record CloseTicket(@CommandKey TicketId ticketId) {
    public Ticket provide(TicketRepository tickets) {
        return tickets.get(ticketId);
    }

    public TicketClosed handle(Ticket ticket, AuditLog audit) {
        audit.record(ticket.id());
        return new TicketClosed(ticket.id());
    }
}
```

For several values return `CommandProvidedValues.of(first, second)`; each is matched to a `handle` parameter in declaration order and consumed once. For a value-or-refusal signature, declare `Object provide(...)` and for example `return ticket == null ? ValidationResult.error("Unknown ticket", List.of("ticketId")) : ticket;`. Blocking validation, unauthorized `AuthorizationResult`, or a failed `CommandResult` stops execution; `ArcOneOf.of(value)` supplies a runtime alternative.

## What `handle` may return

| `handle` returns | Effect |
| --- | --- |
| `void` | Success without a response. |
| A value, or a `CompletionStage` of one | The response. |
| `ValidationResult.error(...)`, `.warning(...)`, `.information(...)` | Added to the result; a blocking severity refuses the command. |
| `kotlin.Pair`, `kotlin.Triple` | Each member is classified on its own; at most one may be the client response. |
| `ArcOneOf.of(value)` | The selected alternative is processed by the same rules. |
| A nested `CommandResult` | Merged into the result. |

For example, `Pair<AuditEntry, TicketClosed> handle(...)` can return `new Pair<>(auditEntry, receipt)` if the entry is server-consumed. Use `CommandResponseValues.of(auditEntry, receipt)` only for dynamic outcomes: erased members cannot describe a client type to proxy generation. A failed access decision is an `AuthorizationResult`, not a validation message. A non-empty list or array of validation results is also recognized.

## Command key and current state

Annotate one record component with `@CommandKey`, or implement `CommandKeyProvider` (`Object commandKey()`) for a derived key. A read model owned by a registered integration may be a `handle` parameter and is loaded by the command key.

```java
@Command
public record ChangeShippingAddress(@CommandKey OrderId orderId, Address address) {
    public void handle(OrderView current, OrderRepository orders) {
        orders.updateAddress(current.id(), address);
    }
}
```

## Consume a returned value on the server

Implement the blocking contract and expose its adapter as a bean; the annotation declares the handled type but does not register the handler.

```java
@HandlesCommandResponseValues({AuditEntry.class})
final class AuditEntryResponseHandler implements BlockingCommandResponseValueHandler {
    @Override
    public boolean canHandle(CommandContext context, Object value) {
        return value instanceof AuditEntry;
    }

    @Override
    public CommandResult<?> handle(CommandContext context, Object value) {
        return CommandResult.success(context.getCorrelationId());
    }
}

@Configuration(proxyBeanMethods = false)
class ResponseHandlerConfiguration {
    @Bean
    CommandResponseValueHandler auditEntryResponseValueHandler() {
        return new BlockingCommandResponseValueHandlerAdapter(new AuditEntryResponseHandler());
    }
}
```

Use `AsyncCommandResponseValueHandler` with `AsyncCommandResponseValueHandlerAdapter` when the handler returns a `CompletionStage`. The adapters are in `io.cratis.arc.java`.

## Return Chronicle events

With the `io.cratis:cratis` dependency, return the `@EventType` event (or a non-empty collection of them) from `handle`; it is appended to the event source named by `@CommandKey`. Return `EventForEventSourceId` to route to another event source and `EventsWithConcurrencyScopes` for explicit concurrency scopes. By default Arc checks each event source's current tail when it appends returned events; the first append is unchecked and scheduled events are not checked. A conflict fails the command with `concurrencyViolation`. To change this, register a `ConcurrencyScopeStrategy` bean (`io.cratis.arc.chronicle`). Return `null` to let Chronicle choose the scope, or `ConcurrencyScope.none` to skip the check for that source. `EventsWithConcurrencyScopes` bypasses the strategy. `@CommandEventSourceType`, `@CommandEventStreamType`, `@CommandEventStreamId` and `@CommandEventSubject` on the command class set defaults for returned events.

For example, `return new EventForEventSourceId(destination, fact);` targets another source. A collection or array can mix plain and explicitly routed events in order. For per-event metadata use the Chronicle wrapper, e.g. `new EventForEventSourceId(destination, fact, streamType, streamId, sourceType, List.of("dispatch"), occurred, subject)`. For instance-derived command defaults implement `CommandEventStreamIdProvider.eventStreamId()` or `CommandEventSubjectProvider.eventSubject()` returning `String`; don't also annotate the same slot.

For a decision based on an observed position, return `EventsWithConcurrencyScopes.builder().event(destination, fact).expectedSequenceNumber(destination, observedPosition).build()`. Use `concurrencyScope(destination, scope)` for an exact scope. The Spring integration stages events until the outermost command succeeds and makes one atomic batch append within one store and namespace; conflicting scopes or heterogeneous causation chains are not split into smaller writes. This does not make unrelated database writes atomic.

## Failures to recognise

These are thrown during registration or execution. During execution the pipeline turns them into a failed result (`hasExceptions()`, HTTP 500, details redacted for callers); fix the cause instead of catching them.

| Exception | Cause | Fix |
| --- | --- | --- |
| `CannotResolveCommandDependency` | A `handle` or `provide` parameter could not be resolved or resolved to null. Carries `commandType`, `methodName`, `parameterName`, `dependencyType`. | Register the bean, or correct the parameter type. |
| `MissingServiceException` | `ServiceResolvers.require(resolver, Type.class)` found no service. | Register it, or use `resolver.resolve(Type.class)` and handle null. |
| `UnableToResolveReadModelFromCommandContext` | A read-model parameter was requested but the command has no key. | Annotate a component with `@CommandKey` or implement `CommandKeyProvider`. |
| `MultipleReadModelResolversForCommandException` | Two integrations claim the same read model with equal ownership. | Keep the read model in one store integration. |
| `MultipleUnhandledCommandResponseValuesException` | A returned `Pair` or `Triple` left more than one value that no server-side consumer took. | Return one client response, or add a consumer for the others. |
| `DuplicateCommandHandlerException` | Two handlers were registered for one command type (startup). | Remove the duplicate manual registration or duplicate module. |

## Policy and pipeline extensions

- On the class or `handle`, `@Authorize(policy = "dispatch", roles = {"operator"}, schemes = {"staff"})` requires an authenticated caller matching the configured policy, roles and schemes. `@Roles("operator")` suffices for a role check. Method policy replaces rather than narrows class policy. Reserve `@AllowAnonymous` for genuinely public commands; do not combine it with an access requirement at the same level.
- Errors normally block, warnings do not. Use `@TreatWarningsAsErrors` for a non-relaxable warning floor. `@AllowCallerValidationSeverity(maximum = ValidationResultSeverity.Error)` allows a caller to relax a preview command via `X-Allowed-Severity`, unless caller thresholds are disabled. See `cratis-arc-validation-kotlin` (where installed) for validator beans and exception mapping.
- Contribute immutable named invocation data with a bean such as `@Bean CommandContextValuesProvider origin() { return command -> Map.of("origin", "dispatch"); }`. In pipeline callbacks use `context.getValues()`, `getPrincipal()`, `getTenantId()` and `getCorrelationId()`; named values aren't credentials.
- Register a `CommandFilter` bean, e.g. `new BlockingCommandFilterAdapter(ctx -> gate.check(ctx))`, where the gate returns a `CommandResult<?>`. For access checks expose an `AuthorizationCommandFilter` via `BlockingAuthorizationCommandFilterAdapter`; return `CommandResult.unauthorized(ctx.getCorrelationId(), reason)` for denial. `AsyncCommandFilterAdapter` and `AsyncAuthorizationCommandFilterAdapter` await stage-returning equivalents.
- To bracket work, expose `new BlockingCommandExecutionScopeAdapter(scope)` as a `CommandExecutionScope` bean. Implement `begin(CommandContext)` and `complete(CommandContext, CommandResult<?>)` on `BlockingCommandExecutionScope`; return `null` to preserve the result. `AsyncCommandExecutionScopeAdapter` still begins synchronously but awaits completion. Clean up on failure as well as success.
- Gate what is offered with `@AvailableFor(audiences = "Plus")`, `@AvailableNot(audience = "Trial")` or `@AvailableWith(block = "Paid")` on the command record. The gate runs before authorization once an `AvailabilityOptions` bean exists; see `cratis-screenplay-availability` (where installed).

## Not supported in this SDK

- Explicit-offset input annotation: validate the original timestamp text before conversion if an offset is mandatory.
- Generated argument captures and automatic protected decision reads: allocate through a server service and explicitly guard the observed position when appending.
- Per-argument alternate lookup key annotation: use `provide` and a repository for a different lookup. Missing required owned state stops invocation; request `Optional<OrderView>` only if absence is a valid case.
- Command-returned stream completion or operation object: invoke the owning API deliberately, outside event-return interpretation. A retry of completion must not append facts again.
- Audit-exclusion annotation: leave secrets outside the command body and use opaque references instead.
- Per-command path, endpoint group, discovery hiding and protocol-only declaration: use host naming conventions and authorization, or keep internal work outside an exposed command.
- No model-bound schema-builder or MVC action wrapping: use the generated record contract or an independent Spring controller with its own response contract.

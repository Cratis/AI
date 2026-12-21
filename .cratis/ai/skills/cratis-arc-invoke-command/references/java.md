# Invoke an Arc command from Java

Use the configured JVM host's `io.cratis.arc.commands.CommandPipeline` with its registered command metadata, handler and integrations. Prefer its asynchronous Java facade. The command and application callbacks below have illustrative names.

## Dispatch and preflight

At host startup, create `var owner = JavaAsyncScope.usingExecutor(executor)` (`io.cratis.arc.java`), then `var commands = owner.commands(pipeline)`. Keep the owner alive through completion. Close it at shutdown to cancel its children; it leaves the supplied executor running. Use `owningExecutorService(pool)` only to transfer shutdown responsibility. If the host already provides an `AsyncCommandPipeline`, use it directly.

```java
var options = new CommandExecutionOptions(correlationId, verifiedPrincipal, scopedResolver);
var command = new ReserveDock(dockId);
return commands.execute(command, options).thenApply(result -> {
    if (!result.isAuthorized()) return denied(result.getAuthorizationFailureReason());
    if (result.getHasExceptions()) return fault(result.getCorrelationId());
    if (!result.isSuccess()) return rejected(result.getValidationResults());
    return accepted(result.getResponse());
});
```

Propagate exceptional completion separately. `commands.validate(command, options)` returns the same stage/result shape without running the handler. Use it for feedback, not as a prerequisite or guarantee. Cancel the original stage's `toCompletableFuture()` to signal its coroutine; cancellation is not rollback confirmation.

On a blocking worker only, `new BlockingCommandPipeline(pipeline).execute(command, options)` returns the result directly; `validate` has the same arguments. Alternatively bind options with `new BlockingCommandPipeline(pipeline, options)` to use `execute(command)` or `validate(command)`; explicit per-call options override bound ones. Do not nest a blocking facade or call it in Arc bounded coroutine work. Interruption cancels work and restores the interrupt flag.

For tenant-aware work use `new CommandExecutionOptions(correlationId, verifiedPrincipal, scopedResolver, tenantId, tenantNamespace)` with host-authorized values. The resolver is scoped by the caller, not created or disposed by these options. Tenant fields default to null. Append `ValidationResultSeverity.Information` to reject warnings as well as errors at severity-filtered stages. With no threshold only errors remain there; with an explicit threshold only findings strictly above it remain. The final optional boolean `exposeExceptionDetails` defaults to false; core still retains diagnostics, so redact at the host boundary.

Inside a live parent execution, compose `commands.execute(child, CommandExecutionOptions.nested(parentContext))` and propagate the child's failure. This preserves parent host metadata and joins its execution rather than starting an independent Chronicle write. Do not report persistence until parent completion.

## Interpret the result

`io.cratis.arc.results.CommandResult<?>` has no typed execute overload. On success use e.g. `result.getResponse() instanceof DockReceipt receipt` to narrow the declared payload. Null is normal for a command without a response and mandatory on failure. `isValid()` means only that the findings are empty; `isSuccess()` additionally requires authorization and no exception messages. Keep `getExceptionMessages()` and `getExceptionStackTrace()` in protected diagnostics.

For each `finding` in `result.getValidationResults()`, use `getReason()`, `getReasonDetail()` and `getMembers()` for classification and field routing; `getSeverity()`, `getMessage()` and optional `getState()` carry feedback. For Chronicle, a constraint conflict calls for resolving the conflicting input; reload decision state on a concurrency finding. In scenarios, `ChronicleCommandScenarios.shouldHaveConstraintViolation(scenarioResult, "unique-dock")` takes the testing scenario result (not a pipeline `CommandResult`) and returns the expected constraint finding. Test a refusal as well as success; assert no write and no completion notification on refusal.

Across services POST the declared JSON to the published command route, or POST it to that route's `/validate` child for preflight. Inspect both status and envelope (normally 200 success, 400 invalid, 403 denied, 503 retryable, 500 fault); a transport or admission failure may not carry a command result.

## Extend the host pipeline only when needed

Register the core interface as a host bean. Java callback interfaces and their adapters live in `io.cratis.arc.java`. Use `Blocking…Adapter` with a synchronous callback, or the matching `Async…Adapter` for a callback returning a `CompletionStage` (not a blocked future).

```java
@Bean
CommandContextValuesProvider regionFacts() {
    return command -> Map.of("region", trustedDeploymentRegion());
}

@Bean
AuthorizationCommandFilter accessFilter() {
    return new BlockingAuthorizationCommandFilterAdapter(ctx ->
        permitted(ctx.getPrincipal()) ? CommandResult.success(ctx.getCorrelationId())
            : CommandResult.unauthorized(ctx.getCorrelationId(), "Access denied"));
}

@Bean
CommandFilter availabilityFilter() {
    return new AsyncCommandFilterAdapter(ctx -> capacity.check(ctx).thenApply(open ->
        open ? CommandResult.success(ctx.getCorrelationId()) : CommandResult.invalid(
            ctx.getCorrelationId(), List.of(ValidationResult.error("Dock is closed")))));
}
```

- Use `CommandContextValuesProvider.provide(command)` for trusted facts available through `ctx.getValues()`. Keep authorization in the authorization filter, before ordinary filters.
- For a unit of work register `new BlockingCommandExecutionScopeAdapter(scope)` as `CommandExecutionScope`. Implement `begin(ctx)` to open work; in `complete(ctx, result)` commit only on success, otherwise roll back. Return null for no additional result. `AsyncCommandExecutionScope` still begins synchronously; its `complete` returns a stage of the nullable result.
- To consume a server-side effect register `new BlockingCommandResponseValueHandlerAdapter(handler)` as `CommandResponseValueHandler`. Implement `canHandle(ctx, value)` (e.g. `value instanceof DispatchNotice`) and `handle(ctx, value)` to process it and return `CommandResult.success(ctx.getCorrelationId())` or a failure. `AsyncCommandResponseValueHandler` keeps the synchronous predicate and returns a stage from `handle`.
- Return a result fragment using the invocation ID: `CommandResult.success(id)` or `success(id, payload)`, `unauthorized(id[, reason])`, `invalid(id, findings)`, `malformed(id)` for unreadable input, `missingHandler(id, commandName)` for broken registration, or `error(id, safeMessage)`. The no-argument success factory creates a new ID. Pipeline merging combines failures rather than replacing them; there is no public merge method.
- `CommandResult.fromException(id, ex)` recognizes an application exception implementing `io.cratis.arc.validation.ValidationFailure` with `getValidationResults()` returning a nonempty list of valid findings; cancellation propagates. Otherwise it retains exception details. Use `CommandResult.exception(id, ex)` only when intentionally retaining an ordinary fault rather than converting validation feedback.

## Reactor follow-up

In a Chronicle reactor, hand follow-up commands to the injected `ChronicleCommandSideEffectHandler` (`io.cratis.arc.chronicle`; a bean under Spring Boot auto-configuration) instead of calling the pipeline with a made-up identity: `sideEffects.executeAsync(new ReserveDock(dockId), DockReactor.class, eventContext)` returns a `CompletionStage<CommandResult<?>>`. `canHandle(value)` tells whether a value qualifies. The value must be one registered command or a non-empty aggregate (collection, array or multi-value response) whose leaves are all registered commands; anything else returns an error result. Commands run sequentially and the first failed result is returned, ending the run. Each is an independent top-level execution, so earlier commands stay durable when a later one fails. Correlation comes from the event context, and its namespace is used as the tenant. The principal is the event's causing identity with no roles, unless the reactor class carries `@ExecuteCommandsAsSystem(roles = {"dispatcher"})`, which runs them as the system identity with exactly those roles (blank roles are rejected). Inspect the completed result and fail the reaction on refusal rather than acknowledging the event; replay and redelivery rules are in `cratis-chronicle-react-to-fact`.

## Not supported in this SDK

- No in-process bind-by-name/body entry point: pass a registered instance or use the HTTP route.
- No typed refusal extractor, missing-handler flag or stable error code on the result (`isRetryable()` marks a `CommandResult.retryable(id, message)` failure): use structured validation reasons where provided; correlate unknown failures with host diagnostics rather than matching messages or retrying automatically.
- No general exception-mapper registration: use `ValidationFailure` for known validation exceptions; leave unexpected faults intact.
- No operation/recovery observations on the command result: use server-side persistence evidence. No receipt-aware occurrence command executor: a reactor follow-up is the only tracked delivery route; do not present an ordinary pipeline call as once-per-occurrence.

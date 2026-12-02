# C#: extending dispatch

Normal callers need only the pipeline. For shared behavior, implement the appropriate Arc command contract and make the implementation discoverable by the host.

## Context and filters

`ICommandContextValuesProvider.Provide(object command)` contributes facts to the command context. For example, with an injected trusted `station`, return `new CommandContextValues { ["Station"] = station.Code }`; do not use editable input as evidence of authorization.

Filters implement `Task<CommandResult> OnExecution(CommandContext context)`. For an `IAuthorizationCommandFilter` return `CommandResult.Unauthorized(context.CorrelationId)` on denial, otherwise `CommandResult.Success(context.CorrelationId)`. An `IAvailabilityCommandFilter` runs before other authorization filters: for temporary unavailability return `CommandResult.Retryable(context.CorrelationId, "Station offline")`. Ordinary `ICommandFilter` implementations run after authorization; for a domain rule return a result with `CorrelationId = context.CorrelationId` and `ValidationResults = [ValidationResult.Error("Station closed")]`, not an authorization denial.

## Execution scopes and returned values

Arc discovers execution scopes (`Cratis.Arc.Commands`) and resolves them from the command's service scope. Per invocation it calls `Begin` on every scope, then `BeginAsync` in the same order, runs filters, validation and the handler, then `Complete` in reverse order (also when validation fails or execution throws), and finally `End` in reverse order. A validate-only request runs none of these callbacks.

- `ICommandExecutionScope`: acquire integration state in `Begin(context)`; in `Task Complete(context, result)` commit only when `result.IsSuccess`, otherwise discard pending work. Keep nested invocation state separate from resource ownership.
- `IAsyncCommandExecutionScope`: implement `BeginAsync(context)` for asynchronous acquisition as well as the base scope contract. All synchronous `Begin` calls run first. Set `AsyncLocal` or other ambient state in `Begin`, because changes made inside `BeginAsync` do not flow back to the handler; if acquisition must be awaited, publish a mutable holder in `Begin` and fill it in `BeginAsync`.
- `ICommandInvocationExecutionScope`: implement `End(context)` to release resources the invocation holds (leases, locks, handles). Arc calls it in reverse order from the pipeline's `finally`, even when a `Begin` or `Complete` threw, and an `End` that throws does not stop the others. That exception still escapes the pipeline instead of being merged into the result, so `End` must not throw. Report or commit in `Complete`; release in `End`.
- Plan for partial initialization: `Complete` can run for a scope whose `Begin` never ran, and `End` for one whose `Begin` threw. Keep per-invocation state on the scoped instance or in `context.Values` and do nothing when it is absent. If a `Complete` throws, Arc merges the exception into the result and still completes the remaining scopes.
- `ICommandOperationExecutionScope`: declare `IsCommitParticipant` and report actual `GetCommitDisposition(context)` for operation recovery; do not equate scope disposal with durable success.
- `ICommandResponseValueHandler`: implement `CanHandle(context, value)` (e.g. `value is AuditEntry`) and `Handle(context, value)` to consume that effect and return its command result. Do not claim ordinary client values. Declare `ICommandResponseValueHandler<AuditEntry>` alongside the runtime contract for tooling; use `ICommandResponseValueHandlerForAttributed<AuditAttribute>` for attributed types, and separately `ICommandResponseValueHandlerForAttributedEnumerable<AuditAttribute>` for supported collections. Markers alone do not consume anything.

## Construct or combine results

Keep the originating `id = context.CorrelationId`. Use `CommandResult.Success(id)` for no payload, `new CommandResult<DockId>(id, dockId)` for a payload, `Unauthorized(id, reason)` for denied access or `Retryable(id, message)` for a temporary refusal. Use `MissingHandler(id, command.GetType())` only for absent wiring, `InvalidBody(id)` for malformed binding, `Error(id, message)` for a fault. `Error(id, exception)` recognizes denial and temporary unavailability; `FromException(id, exception)` additionally preserves typed validation failures. These factories are on `CommandResult`.

`var combined = CommandResult.Success(id); combined.MergeWith(first, second);` mutates the receiver: authorization requires all results, retryable/missing flags accumulate, the first nonempty denial reason survives, and findings, messages and traces concatenate. It does not merge payloads. Inspect `combined.IsSuccess`, not just the last participant’s result.

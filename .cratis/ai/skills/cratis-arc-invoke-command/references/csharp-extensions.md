# C#: extending dispatch

Normal callers need only the pipeline. For shared behavior, implement the appropriate Arc command contract and make the implementation discoverable by the host.

## Context and filters

`ICommandContextValuesProvider.Provide(object command)` contributes facts to the command context. For example, with an injected trusted `station`, return `new CommandContextValues { ["Station"] = station.Code }`; do not use editable input as evidence of authorization.

Filters implement `Task<CommandResult> OnExecution(CommandContext context)`. For an `IAuthorizationCommandFilter` return `CommandResult.Unauthorized(context.CorrelationId)` on denial, otherwise `CommandResult.Success(context.CorrelationId)`. An `IAvailabilityCommandFilter` runs before other authorization filters: for temporary unavailability return `CommandResult.Retryable(context.CorrelationId, "Station offline")`. Ordinary `ICommandFilter` implementations run after authorization; for a domain rule return a result with `CorrelationId = context.CorrelationId` and `ValidationResults = [ValidationResult.Error("Station closed")]`, not an authorization denial.

## Execution scopes and returned values

- `ICommandExecutionScope`: acquire integration state in `Begin(context)`; in `Complete(context, result)` commit only on success, otherwise discard pending work. Keep nested invocation state separate from resource ownership.
- `IAsyncCommandExecutionScope`: implement `BeginAsync(context)` for asynchronous acquisition as well as the base scope contract.
- `ICommandInvocationExecutionScope`: use `End(context)` to unwind invocation-local state independently of commit.
- `ICommandOperationExecutionScope`: declare `IsCommitParticipant` and report actual `GetCommitDisposition(context)` for operation recovery; do not equate scope disposal with durable success.
- `ICommandResponseValueHandler`: implement `CanHandle(context, value)` (e.g. `value is AuditEntry`) and `Handle(context, value)` to consume that effect and return its command result. Do not claim ordinary client values. Declare `ICommandResponseValueHandler<AuditEntry>` alongside the runtime contract for tooling; use `ICommandResponseValueHandlerForAttributed<AuditAttribute>` for attributed types, and separately `ICommandResponseValueHandlerForAttributedEnumerable<AuditAttribute>` for supported collections. Markers alone do not consume anything.

## Construct or combine results

Keep the originating `id = context.CorrelationId`. Use `CommandResult.Success(id)` for no payload, `new CommandResult<DockId>(id, dockId)` for a payload, `Unauthorized(id, reason)` for denied access or `Retryable(id, message)` for a temporary refusal. Use `MissingHandler(id, command.GetType())` only for absent wiring, `InvalidBody(id)` for malformed binding, `Error(id, message)` for a fault. `Error(id, exception)` recognizes denial and temporary unavailability; `FromException(id, exception)` additionally preserves typed validation failures. These factories are on `CommandResult`.

`var combined = CommandResult.Success(id); combined.MergeWith(first, second);` mutates the receiver: authorization requires all results, retryable/missing flags accumulate, the first nonempty denial reason survives, and findings, messages and traces concatenate. It does not merge payloads. Inspect `combined.IsSuccess`, not just the last participant’s result.

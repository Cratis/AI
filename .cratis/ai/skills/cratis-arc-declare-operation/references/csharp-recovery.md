# C#: recovery, commit facts and pipeline specs

Arc records the zero-based invocation index immediately before entering `Execute`. A throw or cancellation stops later entries. On command failure with `NoCommit` (no business commit) or `NotCommitted` (known noncommit), Arc attempts compensation in reverse entry order, including the throwing invocation. `Committed` suppresses reversal. `Unknown` and `Mixed` require reconciliation, not a guess based on the exception.

For specialized recovery add a `CommandOperationFailure` parameter, e.g.:

```csharp
public Task Compensate(ISeatHolds holds, CommandOperationFailure failure, CancellationToken token)
{
    // A failed acknowledgement is not proof the hold was absent.
    return holds.Release(Id, token);
}
```

Use `failure.InvocationIndex` to identify the entry, `InvocationCompleted` to distinguish returned executions, and `IsFailingInvocation` to identify the failing one. `Source` classifies the original failure (`Planning`, `ResponseHandling`, `Execution`, `Cancellation`, `ScopeCompletion`); `CommitDisposition` and `ExceptionMessages` describe its observed commit facts and errors. Planning failures before entry have nothing to compensate.

Recovery has its own token. For example, `builder.Services.Configure<CommandOperationOptions>(o => o.CompensationTimeout = TimeSpan.FromSeconds(12));` changes the shared budget (default 30 seconds; positive, at most 4294967294 ms). An expired budget prevents new callbacks, not a running callback that ignores cancellation. A thrown compensator is recorded; earlier entries are still attempted within budget. Cleanup errors do not replace the original error.

## Pipeline specs

Use `Cratis.Arc.Testing` and import `Cratis.Arc.Testing.Commands`, `Cratis.Arc.Commands` and `Microsoft.Extensions.DependencyInjection`. Configure `holds` to record acceptance then throw, and `Release` to succeed:

```csharp
await using var scenario = new CommandScenario<ReserveSeat>();
scenario.Services.AddSingleton<ISeatHolds>(holds);
var result = await scenario.Execute(new ReserveSeat(id, seat));
result.ShouldHaveCompensatedOperation<HoldSeat>();
```

Assert the provider released **that ID** and the original failure remains. For success, use `result.ShouldHaveExecutedOperation<HoldSeat>()` (completed, not merely entered). For rejected validation or failed preflight use `result.ShouldHaveNoOperationInvocations()`. Scenario methods with the same names assert on its last result; `scenario.Operations` exposes its outcomes. `Validate` alone does not execute operations.

`result.Recovery` is a nullable `CommandRecoverySummary`. Inspect its `CommitDisposition` and `Status`: `NotNeeded`, `Completed` (callbacks returned), `Incomplete` (some did not), `Suppressed` (known commit), `Indeterminate` (unknown/mixed). Assert `StartedCount`, `CompletedCount`, `CompensatedCount`, `FailedCompensationCount`, `UncompensatedCount` to distinguish entry, acknowledgement and cleanup. In the lost-acknowledgement test expect one started, zero completed and one compensated. For an uncertain commit after entry, expect `CommandRecoveryStatus.Indeterminate` and no release.

Each `result.OperationOutcomes` entry is a `CommandOperationOutcome` with `InvocationIndex`, `OperationType`, `ExecutionCompleted`, `Compensation` (`NotNeeded`, `Completed`, `Failed`, `NotAvailable`, `BudgetExpired`, `Suppressed`) and optional `CompensationFailure`. Test batch failure by recording provider calls: the throwing entry must be released before earlier ones, and unstarted entries never appear. Neither recovery property is an HTTP response field.

## Custom execution scope

An execution scope used with operations must implement `ICommandOperationExecutionScope`. For a purely observational scope the contract can be as small as:

```csharp
public sealed class ObservationScope : ICommandOperationExecutionScope
{
    public bool IsCommitParticipant => false;
    public void Begin(CommandContext context) { }
    public Task Complete(CommandContext context, CommandResult result) => Task.CompletedTask;
    public CommandCommitDisposition GetCommitDisposition(CommandContext context) => CommandCommitDisposition.NoCommit;
}
```

For storage, set `IsCommitParticipant` to a stable `true`; at most one scope can coordinate deferred business commit. `Begin` must leave resources cleanable on partial failure without committing. Report `NotCommitted` while deferred; an early committed, mixed or unknown observation can block entry. `Complete` must respect command failure. Even if completion throws, report actual provider facts; a later scope failure cannot erase a known commit. Keep recovery dependencies usable after completion, obtaining fresh provider resources if necessary without losing tenant context. Test known rejection, confirmed commit followed by failure, and ambiguous commit against the real store.

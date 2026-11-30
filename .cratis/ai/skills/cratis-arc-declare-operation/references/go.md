# Declare and recover command operations in Go

Use `github.com/cratis/arc.go/commands` and `github.com/cratis/arc.go/execution` in the command host. Names are illustrative. The caller supplies a stable reservation ID; the provider must release only the matching reservation, even after a lost acknowledgement.

## Declare, register and execute

```go
type seats interface {
    Hold(context.Context, string, string) error
    ReleaseOwned(context.Context, string) error
}
type reserve struct{ ReservationID, SeatID string }

func (reserve) CommandOperation() {}
func (r reserve) Execute(ctx context.Context, s seats) error {
    return s.Hold(ctx, r.ReservationID, r.SeatID)
}
func (r reserve) Compensate(ctx context.Context, s seats, _ commands.OperationFailure) error {
    return s.ReleaseOwned(ctx, r.ReservationID)
}

type requestHold struct{ ReservationID, SeatID string }
func (c requestHold) Handle(context.Context) (commands.Outcome[string], error) {
    return commands.Respond(c.ReservationID, reserve(c)), nil
}

func register(reg *commands.Registry, service seats) error {
    if err := commands.RegisterOperation[reserve, seats](reg,
        func(context.Context, *execution.Scope) (seats, error) { return service, nil },
    ); err != nil { return err }
    return commands.Register[requestHold](reg, commands.Handle(requestHold.Handle), commands.WithOperations[requestHold]())
}
```

`reserve` implements `Operation`, `ExecutableOperation[seats]` and optionally `CompensatingOperation[seats]`. Omit `Compensate` only when no reversal exists; a malformed method is a registration error. Register the exact concrete type you return (`reserve` and `*reserve` differ). The required `Factory[D]` resolves **all** forward and recovery services before any effect consumer or operation runs. Use `struct{}{}` for no dependencies, not nil. Supply optional `di.Key` arguments for build-time catalog checks. Borrowed services must remain usable through recovery and safe across concurrent commands; never retain the factory's scope or resolver.

Call `register(&reg, service)` on a `commands.Registry`, check the error, then `pipeline, err := reg.Build(commands.PipelineOptions{})` and check that error. In an Arc host register with `builder.Commands()` before host build. Only `commands.Execute[string](ctx, pipeline, requestHold{id, seat})` performs the hold. Direct `Handle` only declares it; `Validate` doesn't prepare or execute operations.

## Choose the return shape

- **No response:** declare `(reserve, error)` and `return reserve(c), nil`. A concrete operation, `commands.Operation`, or `commands.Operations` return infers participation. A nil singular operation is absent; even an empty return needs compatible scopes.
- **Several actions:** in a handler returning `(commands.Operations, error)`, `return commands.NewOperations(first, second)`. The zero batch is empty. Construction and `batch.Values()` copy membership, not payloads; don't mutate declarations. Nil members (even typed nils) are rejected. Bare operation slices/arrays and erased `any` operations are invalid; arbitrary DTOs aren't searched.
- **Combine effects:** use `Respond` as above for one explicit response, or `commands.Effects[commands.NoResponse](event, reserve(c))` for effects alone. Register `WithOperations[C]()` for `Outcome` effects even when some branches contain none. `commands.Values[R](...)` permits at most one unconsumed response; `commands.Control[R](controlResult)` carries a control. Controls and other consumers run before sequential operation entry. Never place an operation in the response slot. Failure retracts the response.

## Persistence boundary

Without a committer Arc can still compensate failed inline work. For custom infrastructure register `reg.AddOperationExecutionScope("audit", auditFactory)` only for noncommitting `ExecutionScope`s. For a deferred store use `reg.AddOperationCommitParticipant("store", storeFactory)` with a `Factory[commands.OperationCommitParticipant]` in the sole terminal slot. Check each registration error; both accept optional dependency keys. Unclassified scopes fail build for operation commands. Begin without committing; `ObserveCommit(ctx, invocation)` must report facts without writing or activating services. Confirmed, unknown or mixed persistence before entry bars provider work. Ordinary scopes complete in reverse order, then terminal `Complete` supplies final facts; resources stay alive through recovery.

With Chronicle, use `github.com/cratis/arc.go/integrations/chronicle/sdk`. Configure `chronicle.WithAppendOriginResolver(sdk.ResolveAppendOrigin)` when constructing the `github.com/cratis/chronicle.go` client, not after capture. Create the integration with `sdk.New(client, sdk.Config{Store: store})`, check the error, and check `integration.Install(builder)` before registering the command. This supplies the terminal participant and append observer; don't register another. Return a registered event alongside the operation using `Effects` above: stage the event, hold the seat, then commit. Do not call explicit aggregate commit; its refusal poisons the command even if ignored.

Custom integration `Options.Appends` must supply an `AppendObserver`; detectable absence fails before entry. Immediate writes are attributable only through the configured same client and callback context during observation. A missing resolver, detached context or unrelated client can hide persistence and cause **incorrect reversal**. Prefer returned events; propagate direct append rejections instead of ignoring them. Never reuse a completed transaction or aggregate in recovery.

## Diagnose and test recovery

On failure with started work inspect `result.Completion().Disposition`. `commands.NoPersistedWork` or `commands.NotCommitted` permits reverse-order compensation, including the invocation that returned an error. `commands.Committed` suppresses reversal; `commands.OutcomeUnknown` or `commands.MixedCommit` requires reconciliation. A known rejection is not a lost commit acknowledgement.

A compensator can inspect `failure.InvocationIndex`, `InvocationCompleted`, `IsFailingInvocation`, `Source` (`FailurePlanning`, `FailureResponseHandling`, `FailureExecution`, `FailureCancellation`, `FailureScopeCompletion`), `Completion`, response-free `Original` and original `Cause`. No callback runs if nothing started. Don't use `InvocationCompleted` to decide whether an unacknowledged hold exists.

For a different cleanup budget set `commands.PipelineOptions{Operations: commands.OperationOptions{CompensationTimeout: 5*time.Second}}` or `arc.Options.CommandOperations`. Zero selects 30 seconds; negative is invalid. One detached cooperative deadline covers all reversals. Arc waits for a running callback even if it ignores cancellation; no further callback starts after expiry.

For a fake provider that holds the seat then returns the sentinel `lostAcknowledgement`, with known noncommit, assert the provider released exactly the matching ID and inspect the actual pipeline result:

```go
result, err := commands.Execute[string](ctx, pipeline, requestHold{id, seat})
if !errors.Is(err, lostAcknowledgement) { t.Fatalf("unexpected error: %v", err) }
summary, ok := result.Recovery()
out := result.OperationOutcomes()
if result.IsSuccess() || !ok || summary.Status != commands.RecoveryCompleted ||
    len(out) != 1 || out[0].ExecutionCompleted || out[0].Compensation != commands.CompensationCompleted {
    t.Fatalf("unexpected recovery: %+v, %+v", summary, out)
}
```

Server-only `Recovery()` reports presence, `StartedCount`, `CompletedCount`, `CompensatedCount`, `FailedCompensationCount`, `UncompensatedCount` and status: `RecoveryNotNeeded`, `RecoveryCompleted`, `RecoveryIncomplete`, `RecoverySuppressed` or `RecoveryIndeterminate`. Each copied `OperationOutcome` records `InvocationIndex`, `OperationType` (`reflect.Type`), `ExecutionCompleted`, `Compensation` (`CompensationNotNeeded`, `CompensationCompleted`, `CompensationFailed`, `CompensationNotAvailable`, `CompensationBudgetExpired`, `CompensationSuppressed`) and `CompensationFailure`. Cleanup errors do not replace the original failure. Also test no entry after failed preflight, confirmed commit with no release, and uncertain commit with indeterminate recovery and no release.

## Not supported in this SDK

- Generated adapters, declaration analyzers and dedicated operation assertions — register typed adapters, check registration/build errors and inspect real pipeline observations.
- Modeled system-ability invocation — inject an application provider interface and implement business idempotency explicitly.
- Operations on a protected decision-read command — `Register` refuses `WithProtectedDecisions` combined with `WithOperations` or an operation-returning handler; the `*RegistrationError` matches `commands.ErrDecisionProfile`. Keep that command operation-free, return its event, and run the provider action in a separate reaction to the committed fact.
- Receipt chaining, nested operation workflows and durable retries — return flat declarations; for post-commit or crash-resilient work react to a persisted fact instead. Same-host nested commands are refused when parent or child participates; ignoring the refusal does not make it safe.

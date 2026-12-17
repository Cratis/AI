# Invoke a command in Go

Use `github.com/cratis/arc.go/commands` with the owning Arc application. The host registers commands and extensions on `builder.Commands()` before `builder.Build()`, checks build errors, then calls `app.Start(ctx)` and checks admission started before accepting work. Use `app.Commands()` rather than building a second registry. Application names below are illustrative.

## Execute and inspect

```go
// ReleaseParcel is registered with a string receipt as its client response.
func release(ctx context.Context, p commands.Pipeline, cmd ReleaseParcel) (string, bool, error) {
    r, err := commands.Execute[string](ctx, p, cmd)
    if err != nil { return "", false, err }
    if !r.IsSuccess() {
        return "", false, fmt.Errorf("release refused (correlation %v)", r.Details().CorrelationID)
    }
    receipt, present := r.Response()
    return receipt, present, nil
}
```

Pass the **exact registered Go type**. For an untyped response call `r, err := p.Execute(ctx, cmd)`; `commands.Execute[R]` checks response compatibility (`commands.ErrResponseType`). `Response()` distinguishes absence from a present scalar zero. Failures discard responses. For off-request work, carry trusted facts with `ctx = identity.WithPrincipal(ctx, principal)`, `tenancy.WithTenant(ctx, tenant)` and `correlation.WithID(ctx, id)` (assign each returned context). Preserve the deadline, or derive `ctx, cancel := context.WithTimeout(ctx, budget)` and `defer cancel()`. Cancellation does not imply rollback.

- **Preflight:** `r, err := p.Validate(ctx, cmd)` authorizes and checks input; it neither handles nor commits. Inspect errors and `IsSuccess()` just as for execution.
- **Caller allowance:** e.g. `s := validation.Information; r, err := p.Execute(ctx, cmd, commands.ExecuteOptions{AllowedSeverity: &s})` retains input warnings and errors. Pass at most one options value to execute or validate. Without a caller allowance or command floor only errors survive. A command's inclusive blocking floor cannot be weakened; this allowance does not filter handler-returned findings.
- **Existing scope:** `p.ExecuteScoped(ctx, scope, cmd)` or `p.ValidateScoped(ctx, scope, cmd)` borrows the caller's live `*execution.Scope`. Otherwise let the pipeline own the scope. In callbacks `inv.Scope()` gives the active scope; `inv.CommandContext()` exposes `Principal()`, `Tenant()` and `CorrelationID()`.
- **Named JSON input:** `reg, ok := p.Lookup(name)`; reject a miss. Use `cmd, err := reg.Decode(body)` then `p.Execute(ctx, cmd)` only on successful decoding. `p.LookupCommand(cmd)` resolves a bound instance. Neither lookup executes anything.

## Refusals and transport

A nil call error does not establish success. `r.IsSuccess()` requires `IsAuthorized() && IsValid() && !HasExceptions()`. On refusal inspect `d := r.Details()`:

- For denial use `d.AuthorizationFailureReason`; for invalid input inspect each `d.ValidationResults` finding's `Reason`, `Members`, `Severity`, safe `Message` and optional `State`. E.g. reload for `validation.ConcurrencyViolation`; choose different input for `validation.ConstraintViolation` rather than retrying unchanged.
- For a fault retain `d.CorrelationID`; keep `ExceptionMessages` and development-only `ExceptionStackTrace` out of indiscriminate logging. Check `errors.Is(err, commands.ErrMissingHandler)` on the call-error path for absent registration.
- For persistence inspect `r.Completion().Disposition`: `commands.NoPersistedWork`, `NotCommitted`, `Committed`, `OutcomeUnknown` or `MixedCommit` (all in `commands`). Reconcile uncertainty; even a failed command may have committed. `r.OperationOutcomes()` provides server-side operation evidence, not a client response.

Across services POST JSON to the published command path, or its `/validate` suffix for preflight, using the operation's authenticated context. For example `http.NewRequestWithContext(ctx, http.MethodPost, executeURL, bytes.NewReader(body))`; set `Content-Type: application/json`, send, close the response body and check status **and** decode the envelope into a client DTO (not `commands.Result`). `r.StatusCode()` prioritizes success 200, denied 403, invalid 400, retryable 503, otherwise 500. Admission/body/transport failures can precede that mapping. When publishing a result, `json.Marshal(r)` uses `MarshalJSON`; `r.MarshalJSONWith(encode)` takes a custom response encoder.

## Extend the host only when needed

Use `reg := builder.Commands()` and check **each registration error**. The factory arguments below stand for scoped factories; declare required DI keys after the factory. Do not instantiate extensions at dispatch sites.

- `reg.AddContextValuesProvider("dispatch", factsFactory)` adds ordered trusted preauthorization facts. In `Provide(ctx, inv)` return `commands.NewContextValues(map[string]any{"depot": depot})`; later providers overwrite duplicate names. Read with `inv.CommandContext().Values().Get("depot")`.
- `reg.AddAuthorizationFilter("depot-access", authFactory)` runs before ordinary filters, not instead of declared checks. Use `commands.AsAuthorizationFilter(filter)` in the factory. `reg.AddFilter("capacity", capacityFactory)` adds an ordinary verdict. `OnExecution(ctx, inv)` returns a control and error: e.g. `commands.Success(id), nil` to proceed, `commands.WithValidationResults(id, finding), nil` for a rule, or `commands.Unauthorized(id, safeReason), nil` for denial. A zero control denies.
- `reg.AddExecutionScope("audit", auditFactory)` wraps root execution: `Begin` before authorization in registration order, `Complete` in reverse for entered participants including a failing Begin. Cleanup is bounded, not proof of rollback. For operation commands use `reg.AddOperationExecutionScope("operations", operationScopeFactory)`; see `cratis-arc-declare-operation` for completion and recovery.
- `commands.RegisterResponseValueHandler[DispatchNotice](reg, "notify", noticeFactory)` selects a server-consumed type; `reg.AddResponseValueHandler("notify", noticeFactory)` uses dynamic matching instead. Every matching `CanHandle` consumer runs in registration order; `Handle(ctx, inv, value)` returns a control and error. Implement `commands.ResponseValueContextUpdater` to call e.g. `inv.SetValue("depot", depot)` in `UpdateContext` before response selection, not to change identity. Return only the intended payload to clients.
- For a custom boundary use `commands.WithResponse(id, receipt)` or `commands.Success(id)`; `commands.InvalidBody(id)` denotes malformed input and `commands.FromError[commands.NoResponse](id, err)` maps an error. For explicit presence use `commands.NewResult(details, serialization.Some(receipt))`. `commands.Merge(outer, fragment)` retains outer correlation, ANDs authorization, appends findings/exceptions, keeps the first denial reason and removes a failed response.
- **Nested dispatch:** in a supported command callback use `child, err := inv.Pipeline().Execute(ctx, next)` synchronously; propagate the error or failed verdict. The bound pipeline joins the current execution; do not cache it or substitute `app.Commands()` to escape the parent's completion boundary. Operation-bearing commands have nesting restrictions; do not use this as an independent transaction.
- **Reactor delivery:** import `github.com/cratis/arc.go/integrations/chronicle` as `integration` (Chronicle's own package is also named `chronicle`) and its `sdk` subpackage. Construct `runner, err := integration.NewReactorCommands(integration.ReactorCommandOptions{Store: store, Principal: &servicePrincipal, Replay: integration.LiveOnly, Tenant: tenantForNamespace})`. By default reactor methods **return** the command (or a slice of commands): create `h, err := sdk.CommandEffects(runner, reflect.TypeFor[ReleaseParcel]())` and register it with Chronicle's `chronicle.RegisterReactorSideEffectHandler(registry, h)` before constructing the Chronicle client; check each error, and call `runner.Bind(app)` before observers start. The SDK preflights and executes returned commands in order before acknowledgement; a Go error or an unsuccessful result fails the delivery, and execution stops at the first failure while earlier commits remain and may repeat on redelivery. Off-path, execute imperatively in the handler body with `runner.Execute(ctx, sdk.DeliveryFrom(eventContext, delivery), cmd)`, never in a middleware `After` hook. Each command starts a new root; live-only excludes replay, not redelivery. Opt into `integration.IncludeReplay` only with an explicit replay-safe design.

## Not supported in this SDK

- No named execute overload: look up and decode before executing. No typed business refusal accessor, stable per-fault result code or missing-handler envelope flag: use structured findings, authorization, correlation and the actual Go error. Do not classify by message text; retry only when `Details.Retryable` (`isRetryable`, 503) is set, as `commands.Retryable(id, message)` does.
- No pluggable general exception mapper or distinct availability-filter contract: return a deliberate control for known refusals in the owning integration, use an ordinary filter for shared validation, and leave unknown faults as errors.
- No occurrence receipt-aware command executor: do not replace receipt-backed work with a bare pipeline invocation. Use an owning service with the receipt contract if required.

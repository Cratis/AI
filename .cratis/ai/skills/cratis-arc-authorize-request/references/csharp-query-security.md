# C#: filter requests, narrow rows and guard delivery

## Gate a family of operations

Arc discovers `IAuthorizationCommandFilter` and `IAuthorizationQueryFilter` implementations; do not register them. They run before ordinary filters, and a denial stops the operation. A paged query can fail paging validation before its authorization filter runs. For example, in a staff-only service use `ICurrentPrincipalAccessor.Current` in a filter to check a host-issued clearance. Limit a feature-specific filter to the intended `context.Type` (command) or `context.Name` (query), returning success elsewhere. The optional reason becomes the result's `AuthorizationFailureReason`.

```csharp
using Cratis.Arc.Authorization;
using Cratis.Arc.Commands;
using Cratis.Arc.Queries;

public sealed class StaffQueries(ICurrentPrincipalAccessor callers) : IAuthorizationQueryFilter
{
    public Task<QueryResult> OnPerform(QueryContext context) => Task.FromResult(
        callers.Current?.HasClaim("clearance", "staff") == true
            ? QueryResult.Success(context.CorrelationId)
            : QueryResult.Unauthorized(context.CorrelationId, "Staff clearance required"));
}

public sealed class StaffCommands(ICurrentPrincipalAccessor callers) : IAuthorizationCommandFilter
{
    public Task<CommandResult> OnExecution(CommandContext context) => Task.FromResult(
        callers.Current?.HasClaim("clearance", "staff") == true
            ? CommandResult.Success(context.CorrelationId)
            : CommandResult.Unauthorized(context.CorrelationId, "Staff clearance required"));
}
```

## Narrow rows before counts and paging

Register `builder.Services.AddScoped<IQueryRowNarrowing, VisibleShifts>();` with a scoped access store. In `Cratis.Arc.Queries`, the typed base builds a membership predicate for the read model; it applies to every query of that model unless `AppliesTo(QueryContext)` is overridden.

```csharp
public sealed class VisibleShifts(IShiftAccess access, ICurrentPrincipalAccessor callers) : QueryRowNarrowing<Shift, Guid>
{
    protected override Expression<Func<Shift, Guid>> Key => shift => shift.Id;
    protected override ValueTask<IEnumerable<Guid>> GetAllowedKeys(QueryContext context) =>
        access.VisibleIds(callers.Current, context.CancellationToken);
}
```

Read the caller from `ICurrentPrincipalAccessor.Current`. `QueryContext.AuthorizedPrincipal` is set only when scheme authentication selected a different principal and is `null` otherwise, so do not use it to read the caller. Have the store return an empty set for no access and throw on lookup failure. For a different predicate implement `IQueryRowNarrowing.GetPredicate(Type, QueryContext)` returning `ValueTask<LambdaExpression?>`: null means **not applicable**, never “no access”. Test that totals as well as rows exclude another caller's shifts. Scope the underlying producer too, especially for streams; a delivery guard decides on the whole emission, not individual rows.

## Recheck access on delivery

Arc discovers `IGuardObservableQueryEmission` implementations and constructs guards using the subscription's services. For an all-stream session rule, make the verified session ID the lookup key and re-read it on each emission:

```csharp
public sealed class ActiveSession(ISessions sessions) : StateAwareEmissionGuard<Session>
{
    protected override object? GetKey(ObservableQueryEmissionContext context) =>
        context.Principal?.FindFirst("sid")?.Value;
    protected override ValueTask<Session?> Read(object key, CancellationToken cancellationToken) =>
        sessions.Find((string)key, cancellationToken);
    protected override bool Decide(ClaimsPrincipal? principal, Session session) => session.IsActive;
}
```

Missing key/state, read failure and rejection yield `DenyAndTerminate`; override `OnDenied(context, reason, exception)` for diagnostics. Requested read cancellation propagates. If membership rather than session validity grants access, capture the authorized organization in `QueryContext.SubscriptionScope` in the admission filter and recheck membership against that scope at delivery. Use the emission's principal, not `HttpContext`: the hub subscribe request has ended.

For conditional suppression implement `Task<ObservableQueryEmissionVerdict> Guard(ObservableQueryEmissionContext context)` directly. For example, after a fresh permission check, `return !allowed ? ObservableQueryEmissionVerdict.DenyAndTerminate : paused ? ObservableQueryEmissionVerdict.Suppress : ObservableQueryEmissionVerdict.Allow;`. Suppress skips just this emission; terminate on revocation. Return `Allow` for unrelated `QueryName` values when a rule applies only to particular queries. Revoke access after first delivery without reconnecting; the next protected update must not arrive.

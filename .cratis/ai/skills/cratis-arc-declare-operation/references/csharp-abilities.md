# C#: invoke a modeled system ability

Use a typed interface for each modeled system. Implement it as a scoped `SystemAbilities` adapter; the operation receives the interface, not a service locator. For example:

```csharp
using Cratis.Arc.Commands;
using Cratis.Arc.Commands.Abilities;

public interface IDispatch : ISystemAbilities
{
    Task Allocate(ReservationId id, CancellationToken token);
}

public sealed class Dispatch(IAbilityInvoker invoker, ICommandContextAccessor context)
    : SystemAbilities(invoker, context), IDispatch
{
    protected override string System => "Dispatch";
    public Task Allocate(ReservationId id, CancellationToken token) =>
        Invoke("Allocate", new Dictionary<string, object?> { ["id"] = id.Value }, token);
}

public record AllocateDispatch(ReservationId Id) : ICommandOperation
{
    public Task Execute(IDispatch dispatch, CancellationToken token) => dispatch.Allocate(Id, token);
}
```

Register `builder.Services.AddScoped<IDispatch, Dispatch>();` and supply the host's `IAbilityInvoker` (Arc supplies none). Its `Task<AbilityInvocationResult> Invoke(AbilityInvocation invocation, CancellationToken cancellationToken)` dispatches `System`, `Ability` and `Inputs` to the provider with `IdempotencyKey` and `Causation`. Return `AbilityInvocationResult.ReturnedWith()` (or pass a return value) for success and `AbilityInvocationResult.FailedWith(reason)` for a declared failure. The adapter turns a failed result into `AbilityInvocationFailed`; a thrown invoker exception propagates. Do not use returned data as an operation receipt.

`Invoke` requires an active execute or compensate phase. Its key distinguishes the correlation, operation index/type, phase, system/ability and call ordinal; a retry as another command still needs the business reservation ID. Causation includes `command`, `correlationId`, `operation` and `phase`. To reverse an allocation, expose a separate release ability and call it in `Compensate` with the original ID. For Screenplay discovery keep each statement a direct call on an `ISystemAbilities` parameter using operation inputs. Test the adapter with a recording invoker to check the input map, causation and distinct execution/reversal keys.

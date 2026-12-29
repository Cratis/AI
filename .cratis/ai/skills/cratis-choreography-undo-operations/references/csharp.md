# Operations and undo/redo in C#

## Contents

- Define what can be undone
- Implement the executor
- Register
- Execute, undo and redo
- Map the routes the React client calls

Names such as `RenameModule`, `IModules` and `CommandDispatcher` are illustrative. The types are in `Cratis.Choreography.Operations`; the packages are `Cratis.Choreography` and `Cratis.Choreography.Storage`.

## Define what can be undone

Define each command once, at startup, through `IOperationDefinitions`:

```csharp
using Cratis.Choreography.Operations;

public record RenameModule(Guid Module, string NewName);

public static class ModuleOperations
{
    public static void Define(IOperationDefinitions definitions) =>
        definitions.Define<RenameModule>()
            .UndoWith(ctx => new RenameModule(ctx.Command.Module, ctx.GetMemento<string>()!))
            .CanUndoWhen(
                ctx => ctx.Services.GetRequiredService<IModules>().Get(ctx.Command.Module).Name == ctx.Command.NewName,
                "The module was renamed again after this operation")
            .CanRedoWhen(
                ctx => ctx.Services.GetRequiredService<IModules>().Get(ctx.Command.Module).Name == ctx.GetMemento<string>(),
                "The module changed since the undo");
}
```

- `OperationContext<TCommand>` carries `Command`, the recorded `Operation`, the host's `Services` and `GetMemento<T>()`.
- `UndoWithAsync`, `CanUndoWhenAsync`, `RedoWithAsync` and `CanRedoWhenAsync` take asynchronous delegates.
- `RedoWith` is optional; without it, redo reissues the original command.
- `Define<TCommand>(kind)` names the kind; it defaults from the command type. Defining the same kind twice throws `OperationAlreadyDefined`.

## Implement the executor

```csharp
using Cratis.Choreography.Operations;

public class OperationExecutor(CommandDispatcher dispatcher, IModules modules) : IOperationExecutor
{
    public async Task<OperationExecutionResult> Execute(object command, OperationExecutionContext context)
    {
        if (command is RenameModule rename)
        {
            var previousName = modules.Get(rename.Module).Name;
            var sequenceNumbers = await dispatcher.Dispatch(rename, context.OperationId);
            return OperationExecutionResult.Success(sequenceNumbers, previousName);
        }

        return OperationExecutionResult.Failure($"No executor for {command.GetType().Name}");
    }
}
```

`OperationExecutionContext` holds `OperationId`, `Scope`, `Actor`, `Kind`, `Role` (forward, undo or redo) and `Target` (the operation an undo or redo acts on). The memento returned on the forward run is what the inverse reads with `GetMemento<T>()`.

## Register

```csharp
using Cratis.Choreography.Operations;
using Cratis.Choreography.Storage;

builder.Services.AddCratisChoreographyOperations();
builder.Services.AddCratisChoreographyInMemoryOperationHistory();   // replace with your own IOperationHistoryStorage for production
builder.Services.AddScoped<IOperationExecutor, OperationExecutor>();

var app = builder.Build();
ModuleOperations.Define(app.Services.GetRequiredService<IOperationDefinitions>());
```

`IOperationEngine` is scoped; `IOperationHistory` and `IOperationDefinitions` are singletons. A durable storage implements `IOperationHistoryStorage`: `Append`, `Update(id, change)`, `Get(id)` and `GetFor(scope, actor?)`.

## Execute, undo and redo

```csharp
var outcome = await engine.Execute(new OperationScope(modelId), new OperationActor(userId), new RenameModule(module, "Pumps"));
var undone = await engine.Undo(new OperationScope(modelId), new OperationActor(userId));
var history = await engine.GetHistory(new OperationScope(modelId), new OperationActor(userId));
```

`OperationOutcome.Kind` is `Succeeded`, `Blocked` (with the reason), `NothingToUndo`, `NothingToRedo` or `Failed`. `OperationHistoryItem` has `Id`, `Position`, `Scope`, `Actor`, `Kind`, `Role`, `Status`, `EventSequenceNumbers`, `Started`, `Target`, `CanUndo`, `CanRedo` and `BlockedReason`.

Record an operation without the engine, for work that is not undoable but should appear in the history:

```csharp
var entry = await history.Record(scope, actor, new OperationKind("ImportModules"), async recording =>
{
    var sequenceNumbers = await ImportAll(recording.Id);
    await recording.Associate(sequenceNumbers);
});
```

## Map the routes the React client calls

Choreography does not map them, because authorization and the actor are the host's. Write JSON with camelCase names and enums as strings; a blocked outcome is a normal `200`.

```csharp
var operations = app.MapGroup("/api/operations").RequireAuthorization();

operations.MapGet("/history", (string scope, HttpContext http, IOperationEngine engine) =>
    engine.GetHistory(new OperationScope(scope), ActorOf(http)));

operations.MapPost("/undo", (ScopeRequest request, HttpContext http, IOperationEngine engine) =>
    engine.Undo(new OperationScope(request.Scope), ActorOf(http)));

operations.MapPost("/redo", (ScopeRequest request, HttpContext http, IOperationEngine engine) =>
    engine.Redo(new OperationScope(request.Scope), ActorOf(http)));

static OperationActor ActorOf(HttpContext http) => new(http.User.FindFirst("sub")!.Value);

public record ScopeRequest(string Scope);
```

The client also sends `actor`; ignore it and use the authenticated user. Check that the user may see the scope, and include the tenant in the scope in a multi-tenant service.

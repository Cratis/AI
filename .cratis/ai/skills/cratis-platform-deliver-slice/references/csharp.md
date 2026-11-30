# Deliver a slice in a .NET application

## Contents

- Setup
- Layout
- Event source
- Deciding
- Serving
- Reactions
- Specifications
- Gates
- Inspecting
- Common mistakes
- Not supported in this SDK

Names are illustrative (a parking office issuing permits); use the application's own domain language.

## Setup

- Start from the `cratis` template (`cratis new --language csharp -n <Name>`; `--database` picks
  `mongodb`, `postgresql`, `mssql` or `sqlite`) or follow
  `cratis-platform-start-application`. The host calls `AddCratis` on the builder and `UseCratis` on the app.
- The `Cratis` package adds global usings for Arc commands, queries, validation and authorization, Chronicle
  events, projections, reducers, reactors and read models, `Cratis.Concepts` and FluentValidation. Add
  `using Cratis.Chronicle.Keys;` for `[Key]`, `using Cratis.Arc.Chronicle.Reactors;` for `Invoke`,
  `Refused` and `[ExecuteCommandsAsSystem]`, and `using Cratis.Monads;` for `Result<,>`.
- Specifications live in a separate test project that references the application,
  `Cratis.Arc.Chronicle.Testing` and `Cratis.Specifications.XUnit.v3`; the template has none.

## Layout

The slice folder sits under the application project and holds backend, generated client and screen
together; the namespace mirrors the path. A shared identity lives at feature level.

```text
Permits/Issuing/PermitId.cs            shared identity of the feature
Permits/Issuing/Issue/Issue.cs         command, validator, event type
Permits/Issuing/Issue/Issue.ts         generated from Issue.cs - never edit
Permits/Issuing/Issue/IssueDialog.tsx  screen part of the slice
Permits/Issuing/Active/Active.cs       read model, projection, query
Permits/Issuing/Active/Active.ts       generated
Permits/Issuing/Active/ActivePage.tsx
Permits/Issuing/Issuing.tsx            composition page mounting both screens
```

The template configures this: proxies are written into the project directory, the root namespace is
skipped, one `.ts` is generated per `.cs` file, and existing files are not deleted. A folder's `index.ts`
is a merge target: the generator adds exports for generated files and keeps yours.

## Event source

```csharp
using System;
using Cratis.Chronicle.Events;

public record PermitId(Guid Value) : EventSourceId<Guid>(Value)
{
    public static PermitId New() => new(Guid.NewGuid());
}
```

- Arc picks the command's event source before the handler runs, in this order: an
  `ICanProvideEventSourceId` implementation; else the first public property typed `EventSourceId`, derived
  from `EventSourceId<T>`, or marked `[Key]`; else a newly generated identity.
- Declare exactly one candidate: a typed property and a `[Key]` property have equal priority. An ordinary
  `ConceptAs<Guid>` is not a candidate; derive the identity from `EventSourceId<Guid>`.
- A command that changes an existing entity carries its identity as input
  (`record RevokePermit(PermitId Permit)`). A creating command may return a new `PermitId` with its events:
  the returned identity becomes the append target, but cannot change what the decision already read.
- Return `EventForEventSourceId(otherId, @event)` only for an event that belongs to another entity.

## Deciding

```csharp
[Command]
public record IssuePermit(string Plate)
{
    public (PermitId, PermitIssued) Handle()
    {
        var permit = PermitId.New();
        return (permit, new(Plate));
    }
}

public class IssuePermitValidator : CommandValidator<IssuePermit>
{
    public IssuePermitValidator() =>
        RuleFor(c => c.Plate).NotEmpty().WithMessage("Plate is required");
}

[EventType]
public record PermitIssued(string Plate);
```

| Capability | C# form |
| --- | --- |
| Command | `[Command]` record with a public `Handle()` (`cratis-arc-declare-command`) |
| Returned events | Return one event, a collection, or a tuple with a response value; never append inside `Handle()` |
| Response value | A tuple element; a returned `EventSourceId<T>` also retargets the append |
| Server-generated value | A `[GeneratedValue("permitId")]` `Handle` parameter whose concept implements `IGeneratable<TSelf>` (static `New()`); it is not part of the request or the proxy. As an append target it must be a new event source, refused as `GeneratedIdentifierCollision` otherwise; `Freshness = GeneratedValueFreshness.Unguarded` opts out (`cratis-arc-declare-command`) |
| Secret field | `[NotAudited]` on the property (positional record: `[property: NotAudited]`) or the whole command keeps its value out of the causation recorded with every appended event; personal data takes Chronicle's `[PII]` instead (`cratis-fundamentals-name-value`) |
| Refusal from the decision | Return `Result<TEvent, ValidationResult>` with `ValidationResult.Error("...")`; an empty return is not a refusal |
| Event type | `[EventType]`; its id is the record's name unless given, so renaming a stored event changes its identity (`cratis-chronicle-evolve-event`) |
| Input validation | `CommandValidator<T>` with FluentValidation rules, or validation attributes (`cratis-arc-validate-command`) |
| Rule over stored state | Inject the read model into `Handle` or the validator; read protection is on by default (`cratis-chronicle-protect-decision`) |
| Uniqueness | `[property: Unique("Name")]` on the event, or an `IConstraint` (`cratis-chronicle-constrain-append`) |
| Authorization | `[Roles("...")]` or `[Authorize(Policy = "...")]` on the command (`cratis-arc-authorize-request`) |
| Command operation | Return an `ICommandOperation` with `Execute` and `Compensate` from `Handle` (`cratis-arc-declare-operation`) |

## Serving

```csharp
[ReadModel]
[FromEvent<PermitIssued>]
public record ActivePermit(Guid Id, string Plate)
{
    public static ISubject<IEnumerable<ActivePermit>> AllActivePermits(IMongoCollection<ActivePermit> collection) =>
        collection.Observe();
}
```

- `[FromEvent<T>]` maps same-named event properties; the `Id` property receives the event source id.
  Use `IProjectionFor<T>` for joins, children or removals the attributes cannot express
  (`cratis-chronicle-project-view`), and `IReducerFor<T>` for a fold (`cratis-chronicle-reduce-state`).
- A static method on the read model is a query. Returning `ISubject<...>` from `.Observe()` makes it
  observable; returning the value makes it a snapshot. With Entity Framework Core inject the
  `DbContext` and call `.Observe()` on its set (`cratis-arc-expose-query`).
- Return `IQueryable<T>` for a collection that can grow: Arc applies the caller's page and sort
  (`cratis-arc-page-query`).

## Reactions

```csharp
[ExecuteCommandsAsSystem("permit-office")]
public class PermitNotifications : IReactor
{
    public Task<NotifyHolder> Handle(PermitIssued @event, EventContext context) =>
        Task.FromResult(new NotifyHolder(context.EventSourceId, @event.Plate));
}
```

- A class implementing `IReactor` is discovered; each method whose first parameter is an event type is a
  handler, optionally with `EventContext`.
- **Follow-up command.** Return it as `Task<TCommand>`. A synchronous bare command is not a recognised
  return type and the handler is skipped (CHR0054). Return `IEnumerable<object>` for several commands,
  or events and commands together: all events are appended as one batch first, then commands run in order
  and stop at the first failure. Nothing is rolled back across them.
- **Expected refusal.** Return `Invoke.Command(cmd)` (a `CommandInvocation`) and chain
  `.OnRefused(selector, refusal => compensatingEvent)` or `.Acknowledge(selector)`. Selectors:
  `Refused.ByValidation`, `Refused.ByConstraint("Name")`, `Refused.ByAnyConstraint`,
  `Refused.ByAuthorization`, `Refused.Any` (validation and constraints, never authorization). The first
  matching branch wins. An unhandled refusal fails the partition.
- **System roles.** `[ExecuteCommandsAsSystem("role", ...)]` on the reactor class runs its returned
  commands as a system actor with those roles. It does not cover a command executed by hand through an
  injected `ICommandPipeline`.
- **Once-only.** `[OnceOnly]` on the class excludes the reactor from replay. On a method it skips only
  that handler during replay. Neither stops recovery from redelivering after a failure, which reruns
  commands that already succeeded, so keep follow-ups idempotent.
- Received facts from another event store: `cratis-chronicle-publish-contract`. A job, import or webhook
  executing an existing command: `cratis-arc-invoke-command`.

## Specifications

```csharp
public class when_issuing_a_permit_without_a_plate : Specification
{
    Slice<IssuePermit> _slice;

    async Task Establish()
    {
        _slice = new Slice<IssuePermit>(new IssuePermit(""));
        await _slice.Run();
    }

    [Fact] void should_be_rejected() => _slice.Then.ShouldBeRejected("Plate is required");
    [Fact] Task should_append_nothing() => _slice.Then.ShouldNotHaveAppendedEvents();

    async Task Destroy() => await _slice.DisposeAsync();
}
```

- `Slice<TCommand>` runs the command once through the real pipeline. It is set up with
  `GivenEvents(...)`, `GivenReadModel(...)` and `GivenCaller(principal)`. `Then` asserts the outcome:
  `ShouldBeSuccessful()`, `ShouldBeRejected(reason)`, `ShouldBeDenied()`, and the awaited
  `ShouldHaveAppendedEventsInOrder(...)`, `ShouldHaveAppendedEvent<TEvent>(id, predicate)` and
  `ShouldNotHaveAppendedEvents()`. For the acceptance,
  `ShouldHaveAppendedEventsInOrder(new PermitIssued("AB12345"))` proves exactly one event.
- `ReadModelScenario<ActivePermit>`: `await scenario.Given.ForEventSource(id).Events(...)`, then assert
  `scenario.Instance` or `InstanceForEventSourceId(id)`.
- `ReactorScenario<PermitNotifications>`: deliver with `await scenario.Given.ForEventSource(id).Events(...)`,
  then `scenario.ShouldHaveProduced<NotifyHolder>(c => c.Plate == "AB12345")`. A returned
  `CommandInvocation` is recorded as itself. Call the handler directly when it returns a synchronous
  `CommandInvocation`, because the scenario does not discover that handler without Arc's side-effect
  handlers registered in `Services`.
- Generated values are strict in specifications: an unpinned `[GeneratedValue]` parameter fails the
  command with an exception outcome. Before `Run()`, pin it with
  `_slice.Scenario.PinGeneratedValue("permitId", id)`, or call `AllowGeneration()` (with `Clock(...)`
  and `Tenant(...)` for context-aware values) to prove the factory itself.
- `CommandScenario<TCommand>` covers claims, a fixed clock, tenants and operations. Details are in
  `cratis-specifications-exercise-backend`.

## Gates

| Phase | Command | Passes when |
| --- | --- | --- |
| Backend | `dotnet build` in the application directory | No errors or warnings |
| Specifications | `dotnet test <spec-project>` | The slice's specifications executed and passed; zero is not a pass |
| Client, if generated | The same build | The slice's `.ts` files exist with the backend's names and shapes |
| Frontend, if present | `yarn lint`, then `yarn build` | No errors (use the project's package manager) |

- Every build, in any configuration, regenerates the proxies after compiling when `CratisProxiesOutputPath`
  is set. `-p:CratisProxiesSkip=true` (or `DisableProxyGenerator=true`) skips them, for example
  `dotnet build -c Release -p:CratisProxiesSkip=true`.
- Drift check without writing: build with `-p:CratisProxiesSkip=true`, then run the packaged generator
  with `--check` (exit 0 clean, 2 drift, 1 error). `cratis-arc-generate-proxies` gives the invocation.

## Inspecting

- `/.cratis/commands` and `/.cratis/queries` are anonymous by default in Development and require
  authentication by default elsewhere. Override with `Cratis:Arc:Introspection:RequireAuthentication`,
  or set `Roles` (comma-separated) under `Introspection` to require any listed role. When the host cannot
  enforce authentication, the default protected endpoints are unmapped; explicitly requiring it for
  mapped discovery fails startup. `Introspection:Enabled=false` removes the catalogs.
- `/.cratis/event-model/` shows the model recovered from source in a Debug build running in Development.
- `cratis screenplay conform <model-root> --project <app.csproj>` compares this source structurally with
  the accepted model. The app need not run; a declaration in code missing from the model is blocking.
  - The model root is an authored document with its imports, or a folder for one application.
  - `--project` selects the solution, project or source folder; `--framework` picks the target of a
    multi-targeted project.
  - `--provider` selects `arc`, `marten` or `critter-stack` when `auto` does not resolve the provider.
  - Match the authored addresses with `--domain`, `--module`, `--skip-segments` or
    `--modules-from-namespace-roots` for Arc, and `--feature-root` for Marten or Critter Stack.
  - `--authoring-only-constructs` includes Arc declarations that are not yet executable.
  - Exit 0 means no blocking structural differences, 1 blocking defects, 2 incomplete or could not run.
  - It is structural evidence only; `contract-reconciliation.md` says what it does not prove.
- To publish a command or query as an MCP tool, use a stable snake_case name and a nonblank description:
  `[ExposeOverMcp("issue_permit", Description = "Issue a parking permit for a registration plate.")]`
  (`cratis-arc-expose-mcp-operation`).

## Common mistakes

- A plain concept property does not identify an event stream by convention.
- Do not select several competing identities; resolve the append target explicitly.

## Not supported in this SDK

Every capability in the skill's catalog is available in C#. Two return shapes are refused:

- A reactor cannot return a bare command synchronously. Return `Task<TCommand>` or a `CommandInvocation`.
- A reactor cannot return `CompleteStream` in a collection with events or commands. Return it on its own.

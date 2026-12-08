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
- Specifications have two placements. Use the one the application already has; never add a second.
  - Default, for an application created from the template: a separate `<App>.Specs` project that
    references the application, `Cratis.Arc.Chronicle.Testing` and `Cratis.Specifications.XUnit.v3`. Its
    folders mirror the slice path. The template has no such project; add it.
  - An application that already keeps specifications beside its slices (a Stage-rendered application
    does): add the spec folder beside the slice and keep the project's Debug-only setup. See
    `cratis-specifications-exercise-backend`, `references/csharp-colocated.md`.

## Layout

The slice folder sits under the application project and holds backend, generated client and screen
together. The namespace is the project's `RootNamespace` followed by the folder path; the project's
folder name plays no part. A shared identity lives at feature level.

```text
Permits/Issuing/PermitId.cs            shared identity of the feature
Permits/Issuing/Issue/Issue.cs         command, validator, event type
Permits/Issuing/Issue/Issue.ts         generated from Issue.cs - never edit
Permits/Issuing/Issue/IssueDialog.tsx  screen part of the slice
Permits/Issuing/Issue/index.ts         exports the proxies (generated lines) and the screen (your line)
Permits/Issuing/Active/Active.cs       read model, projection, query
Permits/Issuing/Active/Active.ts       generated
Permits/Issuing/Active/ActivePage.tsx
Permits/Issuing/Issuing.tsx            composition page mounting both screens
Permits/Issuing/index.ts               exports the composition page
App.tsx                                one route per feature, to its composition page
```

- Name a screen for its role (`IssueDialog.tsx`, `ActivePage.tsx`), never `<Slice>.tsx`: `<Slice>.ts` is
  the generated proxy, so `./Issue` would be ambiguous.
- The application shell lives in root-level `Layout/` and components used by several features in
  `Components/<Group>/`. Neither holds a slice's behaviour.
- Where every frontend file goes, and how a screen is exported, mounted and routed:
  `cratis-arc-react-bind-slice`, `references/typescript-structure.md`.
- The template's sample Registration slice contains a reactor that only logs, as a demonstration. Do not
  copy it into a new slice: a state change needs no reactor.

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
| Secret field | `[NotAudited]` on the property (positional record: `[property: NotAudited]`) or the whole command keeps its value out of the causation recorded with every appended event; personal data takes Chronicle's `[PII]` instead (`cratis-fundamentals-name-value` where installed) |
| Refusal from the decision | Return `Result<TEvent, ValidationResult>` with `ValidationResult.Error("...")`; an empty return is not a refusal |
| Event type | `[EventType]`; its id is the record's name unless given, so renaming a stored event changes its identity (`cratis-chronicle-evolve-event` where installed) |
| Input validation | `CommandValidator<T>` with FluentValidation rules, or validation attributes (`cratis-arc-validate-command`) |
| Rule over stored state | Inject the read model into `Handle` or the validator; read protection is on by default (`cratis-chronicle-protect-decision`) |
| Uniqueness | `[property: Unique("Name")]` on the event, or an `IConstraint` (`cratis-chronicle-constrain-append`) |
| Authorization | `[Roles("...")]` or `[Authorize(Policy = "...")]` on the command (`cratis-arc-authorize-request` where installed) |
| Command operation | Return an `ICommandOperation` with `Execute` and `Compensate` from `Handle` (`cratis-arc-declare-operation` where installed) |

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
  (`cratis-chronicle-project-view`), and `IReducerFor<T>` for a fold (`cratis-chronicle-reduce-state` where installed).
- A static method on the read model is a query. Returning `ISubject<...>` from `.Observe()` makes it
  observable; returning the value makes it a snapshot. With Entity Framework Core inject the
  `DbContext` and call `.Observe()` on its set (`cratis-arc-expose-query`).
- Return `IQueryable<T>` for a collection that can grow: Arc applies the caller's page and sort
  (`cratis-arc-page-query` where installed).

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
- Received facts from another event store: `cratis-chronicle-publish-contract` (where installed). A job, import or webhook
  executing an existing command: `cratis-arc-invoke-command` (where installed).

### Returning commands or injecting the pipeline

- Default: return the commands, as above. Chronicle tracks the delivery, and a failed command fails the
  partition, which recovery retries within its retry budget.
- Inject `ICommandPipeline` only when the handler must act on each command's result, as when it drains a
  list in which one refused item must not stop the others. A returned batch cannot do that: it stops at
  the first refusal, including one that `.Acknowledge(...)` or `.OnRefused(...)` handled.
- With an injected pipeline the handler owns the outcome. Check every `CommandResult` and throw for a
  result that must not pass silently; a result nobody checks is a lost failure.

### Draining a to-do list

An automation that acts on everything that is due keeps a read model of pending work and sweeps it when
its trigger arrives. `PermitValiditySet(DateTimeOffset ValidUntil)` is the event that gives a permit its
end date.

```csharp
[ReadModel]
[FromEvent<PermitValiditySet>]
[RemovedWith<PermitRevoked>]
[RemovedWith<PermitExpired>]
public record PermitDueForExpiry(PermitId Id, DateTimeOffset ValidUntil);

[ReadModel]
[Passive]
[FromEvent<PermitValiditySet>]
[RemovedWith<PermitRevoked>]
[RemovedWith<PermitExpired>]
public record PendingPermit(PermitId Id, DateTimeOffset ValidUntil);

[Command]
public record ExpirePermit(PermitId Permit, DateTimeOffset AsOf)
{
    public const string NothingToExpire = nameof(NothingToExpire);
    public const string StillValid = nameof(StillValid);

    public Result<PermitExpired, ValidationResult> Handle(PendingPermit? permit)
    {
        if (permit is null)
            return ValidationResult.Error("There is no permit to expire", reasonDetail: NothingToExpire);
        if (permit.ValidUntil > AsOf)
            return ValidationResult.Error("The permit is still valid", reasonDetail: StillValid);
        return new PermitExpired();
    }
}

public class PermitExpiry(IMongoCollection<PermitDueForExpiry> due, ICommandPipeline commands) : IReactor
{
    [OnceOnly]
    public async Task Sweep(DayStarted @event)
    {
        var permits = await due.Find(permit => permit.ValidUntil <= @event.OccurredAt).ToListAsync();
        foreach (var permit in permits)
        {
            var result = await commands.Execute(new ExpirePermit(permit.Id, @event.OccurredAt));
            if (!result.IsSuccess && !IsNoLongerDue(result)) throw new PermitExpiryFailed(permit.Id);
        }
    }

    static bool IsNoLongerDue(CommandResult result) =>
        result.IsAuthorized && !result.HasExceptions &&
        result.ValidationResults.All(validation =>
            validation.Reason == ValidationResultReason.Rule &&
            validation.ReasonDetail is ExpirePermit.NothingToExpire or ExpirePermit.StillValid);
}

public class PermitExpiryFailed(PermitId permit) : Exception($"Could not expire permit '{permit}'.");
```

- The to-do read model is opened by one event and removed by every event that closes the work. Miss one
  closing event and finished work stays on the list.
- The list only nominates candidates. It can lag, and a retried sweep meets items it already handled. The
  command decides again from its own decision read (`PendingPermit`) and refuses what is gone or not due.
- The command takes the cutoff from the clock event (`AsOf`) and never reads the wall clock, so the list
  and the decision use the same cutoff. A permit whose end date moved past that cutoff is refused on this
  sweep even when the sweep runs late.
- A permit the list did not yet contain when the sweep ran is not expired by it. It waits for the next
  clock event.
- Only those two refusals mean "nothing to do". The command marks each with its own `reasonDetail`, and
  the reactor continues only when every validation result is one of them; it matches the marker, never the
  message.
- Throw on every other unsuccessful result, so the partition fails and stays visible. That
  includes a decision read that changed under the command, a constraint violation, a failed validator, an
  unauthorized result and an exception. A changed read and a constraint violation arrive as validation
  results too, so "not valid" alone does not mean stale.
- Recovery retries a failed sweep within its retry budget, and a retried sweep runs from the start.
  Commands that already succeeded are not rolled back, which is why the recheck in the command is
  required. A partition that keeps failing at the same event is quarantined and is not retried again
  until an operator clears it (`cratis-chronicle-inspect-observer` where installed).
- `[OnceOnly]` keeps a replay from sweeping again for every historical trigger.
- The reactor has no caller. If the command requires a role, an injected pipeline does not get one from
  `[ExecuteCommandsAsSystem]`; give it a trusted principal as described in `cratis-arc-invoke-command` (where installed).
- The list is read from the store that holds the read model; use the application's own read for a store
  other than MongoDB.

### Time

Time passing is not an event, and a reactor does not create a timer.

- Default: the host's scheduler (a hosted background service or an external job) appends an
  application-owned clock event, an `[EventType]` such as `DayStarted(DateTimeOffset OccurredAt)`, and
  the reactor handles it. Nothing runs until that event is appended.
- The reactor selects due work by comparing stored deadlines with the event's time, never with the wall
  clock, and passes that same time to the command that decides, so a late or retried delivery uses the
  same cutoff in both places.
- Work that became due between two clock events waits for the next one, and so does work a lagging list
  did not yet show. Choose the interval from how late the work may be.

### Translation

A translation slice turns a fact owned by another system into a command in the application's own
language. It has its own folder, holding the outside event type and the translator.

```csharp
[EventType]
public record RegistryVehicleAdded(string RegistryNumber, string Plate, string Status);

public class VehicleImport(ICommandPipeline commands) : IReactor
{
    [OnceOnly]
    public async Task Translate(RegistryVehicleAdded @event)
    {
        if (@event.Status != "ACTIVE") return;

        var result = await commands.Execute(new RegisterVehicle(@event.Plate));
        if (!result.IsSuccess) throw new VehicleImportFailed();
    }
}

public class VehicleImportFailed() : Exception("Vehicle registration failed.");
```

- The outside event type mirrors the payload with primitive fields. The slice is the only place that knows
  the other system's names and codes: the event type carries them and the translator interprets them.
- Filter, map, execute the local command, and throw when the result is not successful: a refused import
  must stay visible, not be acknowledged as done.
- Execute the same command the screen and the API use. Never add an import-specific twin: the command
  knows nothing about the other system, so its rules hold for every caller.
- Nothing else consumes the outside event. Read models project the application's own events, here the one
  `RegisterVehicle` produces.
- Declaring the event type connects nothing. An adapter in the host (a webhook or a broker consumer)
  receives the message, validates sender and payload, and appends the outside event under a stable event
  source id with a keyed append (`AppendOnce`), the key derived from the sender's message identity and never from personal data. It
  acknowledges upstream only after a confirmed append or a matching repeat; a key conflict is a different
  message under the same key and is never acknowledged as done. Keyed appends and their results:
  `cratis-chronicle-record-event` (where installed).
- A retry after a failure executes the command again. If the command creates a new identity on each
  execution, the retry creates a second entity or is refused by a uniqueness constraint. Keep a durable
  mapping from the outside key to the local identity, and decide what a repeated message means. Never
  parse an outside key as the local identity or treat equal names as the same entity. Recovering a
  partition stuck on such a retry: `cratis-chronicle-react-to-fact`.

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
  with `--check` (exit 0 clean, 2 drift, 1 error). `cratis-arc-generate-proxies` (where installed) gives the invocation.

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
  (`cratis-arc-expose-mcp-operation` where installed).

## Common mistakes

- A plain concept property does not identify an event stream by convention.
- Do not select several competing identities; resolve the append target explicitly.

## Not supported in this SDK

Every capability in the skill's catalog is available in C#. Two return shapes are refused:

- A reactor cannot return a bare command synchronously. Return `Task<TCommand>` or a `CommandInvocation`.
- A reactor cannot return `CompleteStream` in a collection with events or commands. Return it on its own.

---
name: cratis-migrate-arc-23-to-24
description: Use when upgrading a C# application, with or without a TypeScript frontend, from Cratis Arc 23 to Arc 24, including a build that no longer finds the `Cratis.Choreography.Availability` namespace or reports obsolete `[AvailableFor("...")]` and `[AvailableWith("...")]` after raising `Cratis.Arc.*`, and a client that reads `key` or `conflictingEvent...` from a refused command. Not for other Arc majors, new applications (`cratis-platform-start-application`) or the general upgrade loop of versions, kernel order and deployment (`cratis-platform-upgrade-application`).
---

# Move an application from Arc 23 to Arc 24

Temporary guidance for one upgrade. Reinstall the AI corpus without this profile once the upgrade is merged. Run it inside the loop of `cratis-platform-upgrade-application`, which owns version pairing, kernel order and deployment.

## What changed

Moving to the latest Arc 24 release brings two groups of changes that can break an application. The first applies to clients and specs that read the details of a command refused because a read it depended on changed. The second applies to hosts that reference `Cratis.Arc.Availability`.

| Symptom | Cause | Who is affected |
| --- | --- | --- |
| Client code or a spec finds no `key`, `conflictingEventTypeId`, `conflictingEventType` or `conflictingEventSequenceNumber` on a refused command, or a message no longer names an event type and sequence number | A validation result with reason `concurrencyViolation` and detail `ReadChanged` now carries only `readModel` in its `state`, and its message no longer names an event type or sequence number | Applications that use the Arc Chronicle integration with protected decision reads and read that state or assert on that message |
| The build reports that the namespace `Cratis.Choreography.Availability` does not exist, or that `ChoreographyContextValueSource` is not found | The availability engine moved into `Cratis.Arc.Availability`, which no longer depends on `Cratis.Choreography`. The engine types are in `Cratis.Arc.Availability`, `Cratis.Arc.Availability.Audiences` and `Cratis.Arc.Availability.Context`, and `ChoreographyContextValueSource` is `AvailabilityContextValueSource` | Hosts that reference `Cratis.Arc.Availability` |
| The build reports a type mismatch between `Cratis.Choreography.Availability` and `Cratis.Arc.Availability` types, or the application's audience source is never asked and every gated part is refused | The host also references `Cratis.Choreography` 2.10 or earlier, which has its own copy of the engine. Arc resolves only the Arc types | Hosts that reference both `Cratis.Arc.Availability` and `Cratis.Choreography` |
| Obsolete warnings, which fail a build that treats warnings as errors, on `[AvailableFor("...")]`, `[AvailableWith("...")]`, `AvailabilityExpression.For`, `With`, `When`, `AllOf`, `AnyOf` and `GateNamespace` | Availability is declared with types. The string forms still work in Arc 24 | Hosts that gate parts with the string forms |
| Parts that were served are refused as not available after the raise | Availability configured with `AddArcAvailability` was discarded when `AddCratis()` ran first, so gates were lost and parts were served. The configured gates now apply in either order | Hosts that call `AddCratis()` before `AddArcAvailability` |
| The host stops at startup on an undefined or circular availability | Startup now verifies that every block built on another is defined and that no blocks build on each other in a cycle | Hosts with such a block in their `AvailabilityCatalog` |
| A context value resolves for a part where it was absent, or another declaration of the same name wins | A part now runs in the context scope of its namespace by default. It ran in the application scope | Hosts that declare context values at a scope below the application and do not set `ScopeFor` |
| `IAvailabilityGate.IsGated` answers true for parts that carry no gate | Any part can be suspended, so every part has to be decided | Application code that calls `IsGated` to find the gated parts |
| A `switch` over `AvailabilityVerdict` is no longer exhaustive | The verdict `Suspended` was added, reported to clients with the reason `Suspended` next to `NotAvailable` | Application code that switches over the verdict or compares the reason |

Nothing is suspended until the application suspends a part, so the reason `Suspended` reaches a client only after the application starts using suspensions.

The `@cratis/arc`, `@cratis/arc.react`, `@cratis/arc.react.mvvm` and `@cratis/arc.vite` packages have no breaking change of their own in this move; the first row is a change in what the server sends. A host that does not reference `Cratis.Arc.Availability` and never reads the state or message of a `ReadChanged` refusal has nothing to change here beyond the version raise.

## Inventory before the bump

1. List the versions of `Cratis`, `Cratis.Arc.*` and `Cratis.Choreography` in every `.csproj` and `Directory.Packages.props`, and of `@cratis/arc*` and `@cratis/eslint-plugin-arc` in every `package.json`.
2. Search the frontend, the specs and every other consumer of command results for `conflictingEventTypeId`, `conflictingEventType`, `conflictingEventSequenceNumber` and for `key` read from the `state` of a validation result. List each use.
3. If a project references `Cratis.Arc.Availability`, list:
   - every `using Cratis.Choreography.Availability...` and every use of `ChoreographyContextValueSource`
   - every string form from the table above, with the audience and availability names it uses
   - the registrations of `IAudienceSource`, `IDeclaredAudiences`, `AvailabilityCatalog` and `ContextValueCatalog`, and whether `AddCratis()` runs before `AddArcAvailability`
   - every `ContextValueCatalog.Declare` with its scope, and whether `ScopeFor` is set
   - every call to `IsGated` and every `switch` over `AvailabilityVerdict`
4. If availability is in use, start the application and save the answer of `GET /.cratis/availability` for one caller of each kind the application distinguishes, such as a tenant with and a tenant without a paid package. Done when each answer is on disk.

## Order

1. **Raise the packages.** Raise every Arc package, NuGet and npm, to the latest Arc 24 release in one change, as `cratis-platform-upgrade-application` describes. If the host references `Cratis.Choreography`, raise it to 2.11.0 or later in the same change; from that release it uses the engine in `Cratis.Arc.Availability`. Done when `dotnet restore` ends without a downgrade warning or error.
2. **Move to the Arc namespaces.** Read `references/<language>.md` for the application's backend (`.csproj` → csharp); step 4 routes a TypeScript client (`package.json` → typescript). Done when no file names `Cratis.Choreography.Availability` and the project compiles apart from obsolete warnings.
3. **Declare availability with types.** Follow the same reference. Done when the project builds with warnings as errors, or when every remaining string form is listed with the reason it stays.
4. **Stop reading the removed refusal details.** For each use from the inventory, read `readModel` and nothing else from the `state`. Read `references/typescript.md` for a TypeScript client. Change specs that assert on the event type or sequence number in the message. Done when the search from the inventory finds nothing.
5. **Rebuild and regenerate the proxies** as `cratis-platform-upgrade-application` describes. Regenerated command and query proxies carry the part they are, which the client needs to ask about one part.

## Verify

1. `dotnet restore`, then `dotnet build` with warnings as errors.
2. Run the specs.
3. If availability is in use, start the application and ask `GET /.cratis/availability` as the same callers as in the inventory. Each listed part now also carries a `reason`. Done when each answer lists the same parts as the saved one, or every difference is explained by a gate that was discarded before because `AddCratis()` ran first.
4. For one gated command and one gated query, call it as a caller the gate admits and as one it does not. Done when the first is served and the second is refused with HTTP status 403 and the reason `NotAvailable`.
5. No event, projection or read-model behavior changes in this move, so no replay is needed. The raise brings a newer Chronicle client; apply the kernel order from `cratis-platform-upgrade-application`.

## Finish

Merge the upgrade, then reinstall the AI corpus with the previous profile list: `cratis ai install --profiles <previous> --harnesses <previous> --languages <previous>`. Done when `.cratis/ai.json` no longer lists `cratis/migrate/arc-23-to-24` and this skill is gone.

---
name: cratis-migrate-arc-22-to-23
description: Use when upgrading a C# application from Cratis Arc 22 to Arc 23, including commands that start failing with a read-protection refusal, `CommandReadModelKeysMissing` or `ProtectedReadModelKeyAccessorMissing` after raising `Cratis` or `Cratis.Arc.*`, and a host that no longer compiles on `McpToolCeiling` or `McpRequiresGatedEndpoints`. Not for other Arc majors, new applications (`cratis-platform-start-application`) or the general upgrade loop of versions, kernel order and deployment (`cratis-platform-upgrade-application`).
---

# Move a C# application from Arc 22 to Arc 23

Temporary guidance for one upgrade. Reinstall the AI corpus without this profile once the upgrade is merged. Run it inside the loop of `cratis-platform-upgrade-application`, which owns version pairing, kernel order and deployment.

## What changed

Moving to the latest Arc 23 release turns two protective options on by default for applications that use Arc with Chronicle, and renames part of the MCP hosting API. The npm packages have no change that breaks a build.

| Symptom | Cause | Who is affected |
| --- | --- | --- |
| A command that injects a read model is refused, fails on a concurrent change it used to survive, or stops the host at startup | Read protection is `On` for every project that reaches `Cratis.Arc.Chronicle` (directly, through `Cratis` or through a project reference) and does not set `<CratisReadProtection>`. Arc 22 ran such projects as `Off` | Projects with commands, validators, `Provide()` or `Handle()` that take read models and declare no mode |
| `CommandReadModelKeysMissing` at startup or on the first command | Key lookup needs the metadata the Arc source generator emits; the reflection fallback is off unless `ReadProtection:RequireGeneratedMetadata` is `false` | Every command under `On` that the generator skips, such as a partial command, whether or not it takes a read model; in any mode, a command with a `[LookUpBy]` parameter |
| `ProtectedReadModelKeyAccessorMissing` at startup or HTTP 500 during command execution | `ProtectedReadModelKeyOptions.Strict` is `true`: a composite key type needs generated or registered accessors | Commands under `On` whose key is a record or class of several parts that the generator cannot cover |
| A command spec gets `null` for a read model it used to receive | A replaced or substituted `IReadModels` no longer supplies state to a protected read | Command scenarios that arrange state through a replacement reader |
| Compile error on `McpToolCeiling` or `McpRequiresGatedEndpoints` | `McpToolCeiling` is `McpToolCatalog`, with no forwarder. `McpRequiresGatedEndpoints` is gone, because MCP no longer needs `CapabilitiesOptions.GatedEndpoints` | Hosts that name either type |
| Obsolete warning (an error with warnings as errors) on `MapCratisArcMcp`, string `ExposeQuery`, `TenancyOptions.DevelopmentTenantId`, `IntrospectionOptions.TrustForwardedIdentityHeaders` or `HostBuilderExtensions.DefaultArcSectionPaths` | Each has a replacement. The MCP messages say the old form goes in Arc 24; it still compiles there, so treat it as a warning to clear now, not a deadline | Hosts that call them |
| Header tenancy resolves no tenant | A tenant header with several comma-separated values resolves only when all values are equal | Deployments whose ingress appends to the tenant header instead of replacing it |
| Subscribing to an observable query over server-sent events returns 404 for a signed-in caller | The connection is owned by the caller's name identifier, subject or name; a caller with none of them cannot manage subscriptions | Applications whose principals carry no such claim |
| A validator's `WhenCommand()` and `WhenQuery()` rules swap on an MVC action | PUT, PATCH and DELETE count as command validation, as POST does | MVC controllers with those verbs and such rules |
| A React form shows a validation message twice | `CommandForm` renders a summary for failures no field displays | Forms that already render their own summary |

An application without Chronicle, MCP hosting or any row above has nothing to change beyond the version raise.

## Inventory before the bump

1. List the versions of `Cratis`, `Cratis.Arc.*` and `@cratis/arc*` in every project file, `Directory.Packages.props` and `package.json`.
2. List every project that holds commands and whether it sets `<CratisReadProtection>`. In each one without it, list the commands and validators that take a read model, and the commands marked `[ReadProtection]` or `[Unprotected]`.
3. List every command declared `partial`, private, generic or with a base type from another assembly, every read-model key type that is a record or class with more than one property, and every command spec that replaces or substitutes `IReadModels`.
4. For an MCP host, list the calls to `MapCratisArcMcp` and `ExposeQuery`, the uses of `McpToolCeiling` and `McpRequiresGatedEndpoints`, and the `GatedEndpoints` selection.
5. Run the specs and save the result. Done when the lists exist and the specs pass on Arc 22.

## Order

Read `references/<language>.md` for the application's backend (`.csproj` → csharp) before step 1; this profile installs only the C# reference, because the breaking changes are in the .NET packages.

1. **Pin the mode.** Set `<CratisReadProtection>Off</CratisReadProtection>` in every project from inventory step 2 that declares none. This is what Arc 22 did implicitly, so nothing changes yet. Done when the specs still pass.
2. **Raise the packages.** Raise every Arc package, NuGet and npm, to the latest Arc 23 release in one change, as `cratis-platform-upgrade-application` describes. Done when `dotnet restore` succeeds.
3. **Fix the MCP host and the obsolete calls** with the replacements in the reference. Done when the solution builds without obsolete warnings from Arc.
4. **Adopt read protection, one project at a time.** Change `Off` to `Measure`, run the specs and the application, fix what is reported, then remove the property so the project takes the default `On`. Choose to stop at `Off` only when the upgrade must ship without behavior changes; record the adoption as open work, because `Off` leaves every decision unguarded. Done when each project is on `On`, or its `Off` has a recorded reason.
5. **Cover the keys.** For each project on `On`, clear the generator and accessor failures as the reference describes. Done when the host starts and every command has run once without either exception.
6. **Rebuild and regenerate the proxies** as `cratis-platform-upgrade-application` describes.

## Verify

1. `dotnet build` with warnings as errors, then run the specs. Done when both pass, with command state arranged through the scenario's own `Given`.
2. Start the host with its real configuration. Done when startup reports no refused read-model parameter and no command whose mode was lowered.
3. Run each command that takes a read model. Under `On`, also test a valid key with no instance for a required protected parameter: expect a `rule` validation result and HTTP 400. A nullable protected parameter receives `null`.
4. For an MCP host, request `/mcp` and one other route on the capabilities port without credentials. Done when `/mcp` is refused and the other route answers as its gate selection intends.
5. For the tenancy, server-sent-events, MVC and form rows that apply, repeat the affected request and compare with the Arc 22 result.
6. Arc 23 brings a newer Chronicle client; apply the kernel order from `cratis-platform-upgrade-application`. Read protection changes how commands read and append, not stored events, so it calls for no replay.

## Finish

Merge the upgrade, then reinstall the AI corpus with the previous profile list: `cratis ai install --profiles <previous> --harnesses <previous> --languages <previous>`. Done when `.cratis/ai.json` no longer lists `cratis/migrate/arc-22-to-23` and this skill is gone.

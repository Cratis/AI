---
name: cratis-migrate-arc-24-to-25
description: Use when upgrading a C# application from Cratis Arc 24 to Arc 25, including a build or restore that fails on Swashbuckle or Microsoft.OpenApi after raising `Cratis` or `Cratis.Arc.*`. Not for other Arc majors, new applications (`cratis-platform-start-application`) or the general upgrade loop of versions, kernel order and deployment (`cratis-platform-upgrade-application`).
---

# Move a C# application from Arc 24 to Arc 25

Temporary guidance for one upgrade. Reinstall the AI corpus without this profile once the upgrade is merged. Run it inside the loop of `cratis-platform-upgrade-application`, which owns version pairing, kernel order and deployment.

## What changed

Arc 25 has one breaking change: `Cratis.Arc.Swagger` moved to Swashbuckle.AspNetCore 11 and Microsoft.OpenApi 3. Arc's generated command and query documents are unchanged.

| Symptom | Cause | Who is affected |
| --- | --- | --- |
| Restore reports a package downgrade for `Swashbuckle.AspNetCore` or `Microsoft.OpenApi` | A direct or central pin below the versions Arc now requires: Swashbuckle.AspNetCore 11.0.1 and Microsoft.OpenApi 3 | Hosts that reference `Cratis` or `Cratis.Arc.Swagger`; `Cratis` includes `Cratis.Arc.Swagger` |
| Restore warns that `Cratis.Arc.OpenApi` needs Microsoft.OpenApi below 3 | `Cratis.Arc.OpenApi` stays on Microsoft.OpenApi 2 and targets .NET 10 only, so it cannot share a host with `Cratis.Arc.Swagger` or `Cratis` | Hosts that combine them |
| A Swashbuckle filter, written by the application, no longer compiles | Media types are interfaces now | Applications with their own `IOperationFilter`, `ISchemaFilter`, `IDocumentFilter` or `IRequestBodyFilter` |

A host that uses neither `Cratis` nor `Cratis.Arc.Swagger` and has no Swashbuckle filters of its own has nothing to change here beyond the version raise.

## Inventory before the bump

1. List the versions of `Cratis`, `Cratis.Arc.*`, `Swashbuckle.AspNetCore*` and `Microsoft.OpenApi` in every `.csproj` and `Directory.Packages.props`.
2. List every class that implements one of the four filter interfaces above.
3. For a Swagger host, start the application and save `/swagger/v1/swagger.json`; for a `Cratis.Arc.OpenApi` host, save `/openapi/v1.json`. Done when the file is on disk and holds the command and query routes.

## Order

1. **Resolve the document generator.** Keep what the host uses. One host uses `Cratis.Arc.Swagger` (through `Cratis` or directly) or `Cratis.Arc.OpenApi`, never both. A host that keeps `Cratis.Arc.OpenApi` references the individual Arc packages instead of `Cratis` and stays on .NET 10, because the package supports no other runtime. Done when the project files name one generator.
2. **Raise the packages.** Raise every Arc package, NuGet and npm, to the latest Arc 25 release in one change, as `cratis-platform-upgrade-application` describes. For a Swagger host, raise `Swashbuckle.AspNetCore` to 11.0.1 or later and remove any `Microsoft.OpenApi` pin below 3. Done when `dotnet restore` ends without a downgrade warning or error.
3. **Rewrite the application's own filters.** Read `references/<language>.md` for the application's backend (`.csproj` → csharp); this profile installs only the C# reference. Done when the project builds.
4. **Rebuild and regenerate the proxies** as `cratis-platform-upgrade-application` describes.

## Verify

1. `dotnet restore`, then `dotnet build` with warnings as errors, which turns a leftover version-constraint warning into a failure.
2. Run the specs.
3. Start the application and diff the new document against the saved one. Arc's command and query operations are expected to match. A difference in the application's own operations or schemas comes from Swashbuckle or OpenAPI.NET; judge it against their guides, and stop and report a difference in Arc's operations.
4. No event, projection or read-model behavior changes in this move, so no replay is needed. If the raised `Cratis` brings a newer Chronicle client, apply the kernel order from `cratis-platform-upgrade-application`.

## Finish

Merge the upgrade, then reinstall the AI corpus with the previous profile list: `cratis ai install --profiles <previous> --harnesses <previous> --languages <previous>`. Done when `.cratis/ai.json` no longer lists `cratis/migrate/arc-24-to-25` and this skill is gone.

# Arc 22 to Arc 23 in a C# application

## Contents

- Pin the mode
- Adopt read protection
- Generated key metadata
- Composite key accessors
- Command specs
- MCP host
- Obsolete names
- Recovery

## Pin the mode

Prerequisite: the inventory from the skill is done and the packages are on the latest Arc 23 release, except for "Pin the mode", which is done on Arc 22.

Set the mode in the project file, or in a `Directory.Build.props` that covers the project:

```xml
<PropertyGroup>
    <CratisReadProtection>Off</CratisReadProtection>
</PropertyGroup>
```

The value is `Off`, `Measure` or `On`; any other value fails the build. It applies to the commands declared in that project. A declaration on the command wins over the project: `[ReadProtection(ReadProtectionMode.Off)]`, `[ReadProtection(ReadProtectionMode.On)]`, or `[Unprotected("why")]`, which means `Off` for that command.

## Adopt read protection

Under `On`, Arc reads each supported read-model parameter fresh from its events, guards the append against what the command read, and refuses reads it cannot guard. A guarded read costs more for a key with a long history, because it folds that history instead of returning stored state.

1. Set `<CratisReadProtection>Measure</CratisReadProtection>` and run the specs and the application. `Measure` changes no outcome; it records what `On` would do.
2. Read the counter `cratis.arc.read_protection.events` on the meter `Cratis.Arc.ReadProtection`, grouped by its `category` and `command` tags. The same data appears as Warning log entries and as `read-protection.plan` span events.
3. Fix each category that needs it:

| Category | Fix |
| --- | --- |
| `refused_read` | The `reason` tag names the cause. Change the model to a shape that can be guarded (a flat projection keyed by the event source, or a reducer without an event filter or constructor dependencies), take the model as a parameter instead of calling `IReadModels`, or declare the read advisory |
| `redirect` | `On` would select a different key. Add `[LookUpBy(nameof(Command.Property))]` to the parameter |
| `immediate_append` | Return the event from `Handle()` instead of appending through `IEventLog` |
| `scope_refusal`, `displacement` | Widen or remove the explicit concurrency scope beside the read |

A read that may be stale is declared with `[Unprotected("why")]` on the parameter, the read-model type, or the `Handle()` or `Provide()` method whose body reads. Write the real reason; it is reported.

4. Build and clear the warnings ARCCHR0024 (shape cannot be protected), ARCCHR0028 (read not proven protected) and ARCCHR0033 (aggregate and read model on the same key).
5. Remove the property so the project takes `On`, and run the specs.

Under `On`, a required read-model parameter whose instance does not exist fails the command with a validation result (reason `rule`, message `{ReadModel} does not exist.`, HTTP 400). A nullable parameter receives `null`. A validator must be registered by convention discovery; one that Arc did not construct for the command is refused under `On`.

Startup checks the declared parameter shapes after the application has started and stops the host on a refusal under `On`. `ReadProtection:StartupAdmissionCheck` set to `Log` reports without stopping. To back out in production without a build, set `ReadProtection:MaximumMode` to `Measure` or `Off`; it only lowers the mode and is logged per command at startup. Both keys are also read under `Cratis:Arc:ReadProtection`.

## Generated key metadata

`CommandReadModelKeysMissing` names a command or read-model type for which the Arc source generator emitted no key metadata. At startup Arc checks every command whose mode is `On`, whether or not it takes a read model. The generator ships in the Arc packages as an analyzer, runs in the project that declares the type, and reaches a project through project references too. Check, in this order:

1. The named command is a non-partial, accessible type declared in the application's own project. The generator skips partial types, private and file-local types, generic definitions, types with a base type from another assembly, and commands with a public property whose getter is obsolete or experimental or whose type is inaccessible. The informational diagnostic ARC0031 marks each skipped command; raise its severity in `.editorconfig` to see it in the build output.
2. No package or project reference on the path to the Arc packages removes `analyzers` through `ExcludeAssets`, `IncludeAssets` or `PrivateAssets`.
3. The assembly is not marked with `System.Diagnostics.CodeAnalysis.ExperimentalAttribute`; the generator skips such an assembly.

Done when the host starts and the command runs. Only if the type must keep a skipped shape, keep the reflection lookup by setting `ReadProtection:RequireGeneratedMetadata` to `false` in configuration. Arc then logs one warning per type. The opt-out has no effect on a runtime without dynamic code, such as Native AOT.

## Composite key accessors

`ProtectedReadModelKeyAccessorMissing` names a key type made of several parts for which no accessors exist. The generator covers types it can see completely. The informational diagnostic ARC0030 marks the ones it cannot: partial types, types or base types from another assembly, and types with hidden or overridden members. Register those before the host is built, with every public readable instance property, inherited ones included:

```csharp
using Cratis.Arc.Chronicle.ReadModels;

ProtectedReadModelKeyAccessors.Register<WarehouseKey>(
    new(nameof(WarehouseKey.Warehouse), key => key.Warehouse),
    new(nameof(WarehouseKey.Section), key => key.Section));

public partial record WarehouseKey(string Warehouse, string Section);
```

Register each concrete derived type separately. Registering a type twice throws `ProtectedReadModelKeyAccessorsAlreadyRegistered`. Done when the command that uses the key runs.

Only on a runtime that supports dynamic code can `Strict = false` restore the reflection fallback; under Native AOT, register the accessors. Use the fallback only when a key type cannot be registered; a property left out of a registration weakens the check, and so does the fallback:

```csharp
builder.Services.Configure<ProtectedReadModelKeyOptions>(options => options.Strict = false);
```

## Command specs

Replace state arranged through a replaced or substituted `IReadModels` with the command scenario's own `Given`:

```csharp
_scenario.Given.ForEventSource(id).ReadModel(instance);
_scenario.Given.ForEventSource(id).Events(new MoneyDeposited(100m));
```

Use `ReadModel` when the case needs a known value and `Events` when the history matters. A plain `new CommandScenario<TCommand>()` selects the right log from the command's mode; for an untyped `CommandScenario<object>`, call `EnableDecisionReads()` before seeding or executing. Done when the spec passes without a replacement reader.

## MCP host

| Arc 22 | Arc 23 |
| --- | --- |
| `app.MapCratisArcMcp()` | `app.MapArcMcp()` |
| `ExposeQuery("Namespace.ReadModel.Method", name, description)` | `ExposeQuery<ReadModel>(nameof(ReadModel.Method), name, description)`, which throws `ArgumentException` when the read model has no such method, or `[ExposeOverMcp]` on the query |
| `McpToolCeiling` | `McpToolCatalog`, same members |
| `catch (McpRequiresGatedEndpoints)` | Remove; the type no longer exists |

The old `MapCratisArcMcp` and string `ExposeQuery` still work and only warn.

Arc 22 required `CapabilitiesOptions.GatedEndpoints` for MCP, so the host has a selection. Keep it and nothing changes: `WithMcp` adds the MCP endpoint to it. Remove it only if every route on the capabilities port may require a verified caller. With no selection, the whole port is gated and only the OAuth protected resource metadata route answers without one, so a health probe on that port starts returning 401. Move such a route to another port, or keep the selection.

## Obsolete names

| Obsolete | Use |
| --- | --- |
| `TenancyOptions.DevelopmentTenantId` | `TenancyOptions.FixedTenantId`, key `Cratis:Arc:Tenancy:FixedTenantId` |
| `IntrospectionOptions.TrustForwardedIdentityHeaders` | `ArcOptions.TrustForwardedIdentityHeaders`, key `Cratis:Arc:TrustForwardedIdentityHeaders`, which applies to every request |
| `Microsoft.Extensions.Hosting.HostBuilderExtensions.DefaultArcSectionPaths` | `Cratis.Arc.HostBuilderExtensions.DefaultSectionPaths` |

## Recovery

- A command is refused and the cause is unclear: set that project back to `Measure` and read the `reason` tag of its `refused_read` entries.
- Header tenancy resolves no tenant: make the ingress remove every incoming tenant header and set exactly one value. A tenant identifier that contains a comma cannot be sent in the header.
- Server-sent-event subscriptions return 404 for signed-in callers: issue a name identifier, subject or name claim to the principal.
- A form shows a message twice: remove the application's own summary, or pass `validationSummaryComponent={() => null}` to `CommandForm`.

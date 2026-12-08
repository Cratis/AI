# Context, identity and provided values

## Contents

- The `$` namespaces
- `$context` paths
- `$identity` paths
- The `identity` block
- Provided values
- The `context` block and business time
- Environment values

Names in the examples are illustrative.

## The `$` namespaces

| Namespace | Where it is valid | Holds |
| --- | --- | --- |
| `$context.` | Commands, queries, reactions, policies, `provide` | The call being handled. |
| `$identity.` | The same places | The caller. Shorthand for `$context.identity.`. |
| `$env.` | Mappings, conditions, system settings | Deployment configuration. |
| `$strings.` | Messages, labels and titles | Localized text; see the `cratis-screenplay-model-interaction` skill. |
| `$eventSourceId`, `$eventContext.`, `$causedBy.` | Projections only | Metadata of the event being projected. |

Projection metadata and command context are different namespaces; neither falls back to the other.

## `$context` paths

| Path | Value |
| --- | --- |
| `$context.command.<property>` | A property of the command being handled. |
| `$context.arguments.<name>` | A parameter of the query being answered. |
| `$context.tenant` | The tenant. |
| `$context.occurred` | When the call was received. |
| `$context.causedBy.subject`, `.name`, `.userName` | The identity recorded as the cause. |
| `$context.causation.type` | What kind of cause started the call. |
| `$context.identity.…` | The caller; the same members as `$identity`. |
| `$context.<provided name>` | A value declared with `provide`. |

An unknown path warns (`PLAY0153`). In `produces` mappings only `occurred`, `causedBy` and the three caller name fields bind executably; see Mapping sources in [commands.md](commands.md).

## `$identity` paths

`id`, `name`, `userName`, `isAuthenticated`, `roles`, `claims.<name>`, and every detail declared in the `identity` block.

## The `identity` block

Declares what the application knows about a caller beyond the built-in members. At most one block in the model, at the application root.

```play excerpt
identity
  employeeId EmployeeId from claim "employee_id"
  department String optional from claim "department"
  team Team optional from query MyTeam by $identity.id
```

| Source | Form |
| --- | --- |
| Claim | `<name> <Type> from claim "<claim>"` |
| Query | `<name> <Type> optional from query <Query> by <expr>`; the query declares a key and returns one result. |
| Code | The typed line followed by one `file <path>` or one fenced block. |

Each detail has exactly one source. The declaration states intent; it compiles, and executable binding refuses a model that depends on it (`PLAY0268`). The host decides refresh and caching.

## Provided values

`provide` adds a named, typed value to `$context` for everything beneath the level where it is written: application root, module, feature or slice.

```play
concept DepotId : Uuid

module Fleet
  provide region String from "Nordics"
  provide depot Depot optional from host

  feature Vehicles
    slice StateView Depots
      readmodel Depot
        id DepotId key
        name String

      projection DepotProjection => Depot
        from DepotOpened
          id = $eventSourceId
          name = name

      event DepotOpened
        name String

      query DepotByKey => Depot optional
        by id DepotId

    slice StateView DepotVehicles
      provide depot Depot optional from query DepotByKey by $context.arguments.depotId

      readmodel DepotActivity
        depotId DepotId key
        parked Int

      projection DepotActivityProjection => DepotActivity
        from VehicleParked
          depotId = $eventSourceId
          count parked

      event VehicleParked

      query ActivityByDepot => DepotActivity optional
        by depotId DepotId
```

| Source | Meaning |
| --- | --- |
| `from "<literal>"` or `from <expr>` | A constant or another context path. |
| `from host` | The running application supplies it. |
| `from query <Query> [by <expr>]` | Looked up per call. |
| `file` or fenced block under the line | Computed in code. |

- The nearest declaration wins; an override keeps the type.
- `tenant`, `identity`, `causedBy`, `causation`, `occurred`, `audiences`, `command` and `arguments` are reserved names.
- Provided values may not read each other in a cycle.

In the example, the query's `depotId` argument is what `$context.arguments.depotId` reads, and `DepotByKey` receives it as its `id`. Use a provided value for something many slices need about the current call, such as the selected site or plan, instead of repeating a read in every command.

## The `context` block and business time

```play
time zone "Europe/Oslo"

context
  officeClock time zone
```

The application `time zone` is the default zone for `today` and `now`. A `context` member declared `time zone` is a per-call zone the host supplies; a command selects it with `calendar from $context.officeClock`. Use it when different tenants or sites keep different business days.

## Environment values

`$env.<NAME>` names a value the deployment supplies. `screenplay environment` lists every key a model needs and marks which are secrets. Keep credentials out of the model: declare `secret <Name>` at the application root and bind a system setting to it.

# Policies, personas and processing purposes

## Contents

- [Policies](#policies)
- [Attaching a policy](#attaching-a-policy)
- [Policies that decide from state](#policies-that-decide-from-state)
- [Personas](#personas)
- [Processing purposes](#processing-purposes)

Names in the examples are illustrative.

## Policies

A `policy` names an access rule once, at the application root.

```play
policy Dispatchers
  require authenticated and (role "Dispatcher" or role "FleetManager")
```

One `require` line, built from:

| Term | True when |
| --- | --- |
| `authenticated` | The caller is signed in. |
| `anonymous` | The caller is not signed in. |
| `role "<role>"` | The caller has the role. |
| `claim "<claim>" matches subject` | The claim equals the identifier the command or query acts on. |
| `claim "<claim>" matches "<value>"` or `matches <property path>` | The claim equals a constant or a property of the authorized command or query. |
| `not`, `and`, `or`, parentheses | Combination; `and` binds tighter than `or`. |

A policy may instead hold one `file <path>` or one fenced code block, never both a body and `require` (`PLAY0440`). A declarative policy is evaluated by specifications; a code body is opaque. Signing in identifies the caller; it does not satisfy a role or claim.

## Attaching a policy

`authorize <policy expression>` goes on a module, a feature, a command, a query or a toolbar button. Every enclosing gate must also pass, so an inner policy can narrow access and never widen it. Repeated lines combine with `and`. Authorization runs before validation; a refused call produces nothing.

`authorize` decides who may call. Whether a capability is offered at all (plan, rollout, suspension) is `available`, taught in the `cratis-screenplay-availability` skill.

## Policies that decide from state

```play
policy PlanAllowsExport
  reads SitePlan as plan by siteId
  require authenticated and plan.exportEnabled == true
```

- `reads <ReadModel> [as <alias>] [by <property>]`: `by` names a property of the command or query being authorized.
- A read that finds nothing denies.
- Executable binding admits a read property compared with a constant. Comparing with `$identity` or with a property of the authorized call compiles and is refused at binding (`PLAY0268`).
- A policy may declare typed inputs as `<input> <Type>` property lines so it does not depend on how each command names its key; the command or query then maps them as `<input> = <property>` lines beneath `authorize <Policy>`, and an unmapped input takes the same-named property.

## Personas

A `persona` names a kind of person the application serves, at the application root.

```play
persona Dispatcher
  goal "Keep every vehicle assigned and moving."
  policy Dispatchers
```

`goal` lines record intent; `policy` ties the persona to its access rule; `position` and `size` only preserve a board arrangement. Specifications use `given caller as <Persona>` to run as one.

## Processing purposes

A `purpose` records why the application uses personal data. It is reporting metadata: it enforces nothing and does not establish lawfulness.

```play
purpose FleetOperations
  description "Running the fleet day to day."
  basis contract
  subjects driver
  retention "5 years after the vehicle is retired"
  recipient "Insurance provider"

module Fleet
  purpose FleetOperations
```

| Line | Value |
| --- | --- |
| `basis` | `consent`, `contract`, `legalObligation`, `vitalInterests`, `publicTask`, `legitimateInterests`; optional quoted legal reference. |
| `interest` | Quoted legitimate-interest statement. |
| `condition` | For special-category data: `explicitConsent`, `employmentLaw`, `vitalInterests`, `notForProfit`, `madePublic`, `legalClaims`, `substantialPublicInterest`, `healthCare`, `publicHealth`, `research`. |
| `authorization` | Quoted authorization in law for criminal-offence data. |
| `subjects` | Comma-separated categories of data subjects. |
| `retention` | Quoted period or criteria. |
| `recipient` | Quoted recipient category. Repeatable. |
| `transfer "<destination>" safeguard "<safeguard>"` | Repeatable. |
| `erasure exception` | `expression`, `legalObligation`, `publicTask`, `publicHealth`, `archiving`, `legalClaims`. |

Reference a purpose with a `purpose <Name>` line on the module, feature or slice that uses the data. Mark the personal values themselves with `pii` on their concepts (see Compliance markers in [concepts-and-generated-values.md](concepts-and-generated-values.md)). `screenplay report processing` produces the record of processing from these declarations, and the `purposes` completeness check reports slices that handle personal data without a purpose.

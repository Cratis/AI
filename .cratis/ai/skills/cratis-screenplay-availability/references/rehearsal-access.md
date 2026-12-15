# Rehearsal access gates

A `rehearsal` is a stage inside the production deployment with its own settings, data and availability preset. Selecting one is gated like a command or query: availability first (is it there for you), then authorization (are you allowed). This page covers only those gates; declaring a rehearsal's `grants`, `suspends` and settings is in Screenplay's `rehearsals.md`.

Use it when a model declares or reviews a `rehearsal` with `available`, `authorize` or `overrides`.

## Syntax

```screenplay excerpt
audience Rehearsers
  description "May work in rehearsals"

audience Testers
  description "May try parts on and off in a rehearsal"

policy RehearsalUsers
  require role "Tester" or role "Developer"

rehearsal Staging
  description "Trying changes against live data"
  available for Rehearsers
  authorize RehearsalUsers
  overrides narrow for Testers
    authorize RehearsalUsers
```

| Line | Meaning |
| --- | --- |
| `available for\|when\|with ...` | The availability gate grammar, as on a module or slice. Several lines all have to hold. |
| `authorize <Policy>` | One declared policy that decides from the caller alone. At most one per rehearsal. |
| `overrides narrow\|widen for <Audiences>` | Who may override availability per request inside the rehearsal. `narrow` switches parts and audiences off only; `widen` switches them on and off. An optional nested `authorize <Policy>` adds a policy. |

## Rules

- The gates are decided against the caller's production grants (tenant, user and system, including named systems), never against the rehearsal's own preset or the audiences it grants. A rehearsal cannot make itself available.
- With one gate, that gate decides; `available` alone still requires an authenticated caller.
- With neither gate, nobody may select the rehearsal outside Development. The compiler reports this as information (`PLAY1223`).
- Without `overrides`, nobody may override availability inside the rehearsal outside Development. Suspensions a rehearsal declares are never overridable, and production always runs as declared.
- A refused caller is told which gate refused. `NotAvailable`: an operator can grant the audiences the rehearsal is available for. `Forbidden`: the application decides who satisfies its policy. Whether switching is allowed at all, and operator locks, are runtime refusals, not model content.
- A policy named by `authorize` has no inputs and no `reads`, because there is no command or query to supply them.

## Diagnostics

| Code | Severity | Repair |
| --- | --- | --- |
| `PLAY1221` | Error | `authorize` (on the rehearsal or under `overrides`) names an undeclared policy. Declare it with `policy <Name>`. |
| `PLAY1222` | Error | The rehearsal's `authorize` policy has inputs or `reads`. Name a policy that decides from the caller alone. |
| `PLAY1223` | Information | Neither `available` nor `authorize` is declared. Add `available for <Audience>`, `authorize <Policy>` or both. |

`authorize` combining policies is a malformed rehearsal (`PLAY1213`).

## Executable model

Rehearsals are carried from ESM v74. Access (`available`, `policy` and `overrides` with `permission`, `available` and optional `policy`) needs ESM v77. A model whose rehearsals declare no access keeps v74 and its bytes. Targets must admit the version separately.

## Who enforces it

Arc registers the rehearsals with their access and resolves each request's rehearsal, refusing a selection as `not-available` or `forbidden`. AuthProxy lets an authorized person select a rehearsal and passes Arc's refusal through. Stage renders the declared rehearsals. The reference evaluator answers `Selectable`, `NotAvailable` or `Forbidden`.

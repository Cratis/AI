# Review defaults in Go

What the Go Chronicle client and Arc backend do when the code says nothing. Check these before reporting a finding that depends on a default.

## First-append check

- The default strategy is optimistic, and it does not check the first append into a scope: an empty tail is left unchecked.
- `chronicle.WithCheckFirstAppendIntoAScope(true)` at dial turns that empty tail into a checked absence for every append. An explicit scope on one append wins over it.
- `chronicle.WithDefaultConcurrencyStrategy(strategy)` replaces the strategy; read it when present.
- Finding: a command that opens a new event source or stream and decides something, with the option unset and no explicit scope.

## Default ids

| Artifact | Stored id when none is given | A rename or package move |
| --- | --- | --- |
| Event type | The Go type name | Changes the id on a rename only |
| Reactor, reducer, projection | The package import path plus the type name | Changes the id either way |

`events.WithID("attendee-registered")` and `reactors.WithID("welcome-email")` pin an id, and it then never changes. Compare declared ids with `cratis chronicle event-types list` and `cratis chronicle observers list`.

## Identity drift check

This SDK has no check that compares declared artifacts with the store before registration. Compare the ids by hand with the store commands above.

## Decision reads

The Go Arc backend guards decision reads only for a command registered with `commands.WithProtectedDecisions`. `commands.WithUnprotectedDecisions` marks a command's reads as advisory. A command with neither has no guarded reads, so a read there is a guard only when the append carries a concurrency scope or a kernel constraint covers the rule (`cratis-chronicle-protect-decision` (profile `cratis/application`), `cratis-chronicle-constrain-append` (profile `cratis/application`)).

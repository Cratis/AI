# Elixir review checklist

Use for OTP applications with Arc or Chronicle. Consume authorized `mix format --check-formatted`, `mix compile --warnings-as-errors` and `mix test` results for the changed apps; confirm that `:arc_analyzer` is configured when relying on its findings. Names are illustrative.

## Application architecture

- **Commands:** declare `use Cratis.Arc.Command`, one `key: true` field when targeting an existing Chronicle source, and `handle/2`. Put prerequisite reads in `provide/2`, after authorization and validation; use `ctx.provided` in the decision. Return the event instead of appending from a normal Arc handler; verify an explicit `{:append, {source_id, event}}` override targets the intended source.
- **Queries:** declare `use Cratis.Arc.ReadModel` and `query :name do ... end` or `observe :name do ... end`; the removed `@query`/`@observe` attributes raise a CompileError. An observable query needs `watch:` for Chronicle read-model changes or `topics:` for explicit notifications. For large collections page at the provider and return `Cratis.Arc.Page` with the authorized total; don't load an entire collection for one page.
- **Tenancy:** resolving a tenant selects a namespace but does not enforce tenant presence or membership. Require application or host authorization for those checks, including subscription access. `Cratis.Arc.Notifier` is node-local; use application fan-out such as `Phoenix.PubSub` for cross-node notifications.

## Analyzer catalog

- **`ARCE0001` warning:** a schema and `handle/2` without `use Cratis.Arc.Command` can be missed by discovery.
- **`ARCE0002` error:** a command or query cannot be both anonymous and restricted.
- **`ARCE0003` warning:** `observe` without `watch:` or `topics:` will not deliver changes; give it a trigger or use `query`.
- **`ARCE0004` warning:** a direct Chronicle append in an Arc command bypasses the intended response path; return events.
- **`ARCE0005` error:** two commands or queries resolve to the same route; make the public routes distinct.
- **Coverage:** the analyzer sees declarations and reported calls, not arbitrary calls hidden in helpers or the value a handler returns. Verify actual routing and result shape in the review.
- **Suppression:** `@arc_analyzer ignore: ["ARCE0001"]` on a module switches a rule off for it. Treat each one as a suppression that needs a stated reason. Warnings fail the build only under `mix compile --warnings-as-errors`.

## Decision safety

- **Decision safety:** for direct Chronicle work, carry an expected tail with `ConcurrencyScope.for_event_source/2` and the `:concurrency_scope` append option, or for a protected read use `Cratis.Chronicle.decide` with `DecisionReads.get` inside it. On conflict take a fresh decision, not a fresh tail attached to the same stale event. Verify Arc's own pipeline behavior separately from a direct Chronicle unit of work.
- **Observation:** exercise re-delivery of reactor work before relying on an external side effect. For views, allow for asynchronous projection catch-up; a read right after a successful command need not see its event yet.

## Specifications

- **Pipeline assertions:** use `Cratis.Arc.Test.CommandScenario` or `Cratis.Arc.Test.Case`. For example, use `Cratis.Arc.Test.assert_invalid(result, :depot_id)` for a refused reassignment and `refute_appended` for its event. Where multiple rules share the member, inspect the specific validation reason or constraint detail as well.
- **Not supported in this SDK:** no chain of tenant resolvers; configure one resolver or implement resolution ordering in a custom resolver. No built-in connection or subscription caps; enforce them at the host or edge when needed.
- **Test fidelity:** the in-memory Chronicle test kernel has no read-model query surface. Use it for command append, constraint and concurrency specs, but get real kernel evidence for Chronicle-backed query, projection and LiveView list behavior.

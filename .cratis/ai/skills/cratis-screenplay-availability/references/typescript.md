# Availability in TypeScript

## Node server (Arc for TypeScript)

Not supported in this SDK: the Screenplay availability and `provide` runtime, including audiences, operator suspension and the `/.cratis/availability` query. Nothing in a Node Arc host enforces a model's `available` or `provide` lines. Use the SDK's role and policy authorization for who may call and command validation for state-based refusals instead, and keep parts whose audiences or suspension must be enforced on a C# or Elixir Arc host.

## Browser client (`@cratis/arc`, `@cratis/arc.react`)

A frontend over a host that enforces availability reads it from `/.cratis/availability`. The client APIs are in `@cratis/arc/availability` and `@cratis/arc.react/availability`. A `part` is the full name of a command or read model, or a generated proxy. Prefer the proxy generated from the owning host: an unknown part has no refusal entry, so these helpers can report it as available.

- `AvailabilityProvider` observes what is not available to the current context and keeps it live. Until the first answer arrives, nothing is reported as available; a failed update keeps the last successful answer.
- `useIsAvailable(part, args?)` returns a `PartAvailability` (`isAvailable`, `isKnown`, `reason`, `isNotAvailable`, `isSuspended`). Pass `args` for a gate that reads `arguments.<name>`.
- `RequireAvailable` shows its children only while `part` (with optional `args`) is available, with optional `whileLoading`, `unavailable` and `suspended` content.
- `useAvailableItems(items, partOf)` keeps the navigation items or screens whose part is available; an item without a part is always kept.
- `useAvailability()` returns the current `Availability` and re-renders when it changes.
- `askAvailability(part, args?)` asks once outside React. When the server could not decide, the answer is `PartAvailability.unknown`, not available.
- `ObserveAvailableParts` is the observable query itself, with optional `part` and `arguments`.
- `isNotAvailable(result)` and `isSuspended(result)` tell a refused command or query result apart by its reason.

Hiding is presentation; the server still refuses. Binding these to slices belongs to `cratis-arc-react-bind-slice`.

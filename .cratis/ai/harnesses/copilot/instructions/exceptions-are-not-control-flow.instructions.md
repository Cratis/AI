---
applyTo: "**/*.cs,**/*.ts,**/*.tsx,**/*.go,**/*.kt,**/*.kts,**/*.java,**/*.ex,**/*.exs,**/*.py"
paths:
  - "**/*.cs"
  - "**/*.ts"
  - "**/*.tsx"
  - "**/*.go"
  - "**/*.kt"
  - "**/*.kts"
  - "**/*.java"
  - "**/*.ex"
  - "**/*.exs"
  - "**/*.py"
profile: cratis/engineering
audience: engineering
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Exceptions are not control flow

- Never use an exception to choose a path, refuse, answer or hand an expected outcome to a caller. A refusal, a missing thing, invalid input, a failed lookup and "not allowed" are outcomes: return them in the signature (`Option`, `Result`, a closed set of outcome types, a tagged union, a value and an error), so every caller must handle each case. A thrown outcome is missing from the signature and skips every layer between the `throw` and its `catch`.
- Never `throw` so that a `catch` further up turns it into a response, a status, a log line or another return value. That is a jump through the call stack, even when the `catch` is three files away. An exception type that exists to be caught and reported as an ordinary answer (`...RefusedException`, `NotFoundException`, `ValidationFailedException`) is the same mistake: replace it with an outcome.
- Throw only for a fault the caller cannot act on: a broken invariant, a programming error, a dependency that is away. Let it propagate to the boundary that reports faults (request, message, process). Never catch it to return `false`, an empty result or a default, because that turns a fault into an answer (`effect-boundaries`).
- Catch to release a resource (`finally`, `using`, `defer`), to add context and rethrow, or at the one boundary that reports faults. Never catch to choose between branches.
- Ask before acting: `TryParse`, `TryGetValue`, a null or bounds check, `Any`, a pattern match, `FirstOrDefault`; never call and catch the failure.
- When a framework contract returns only a boolean or nothing, decide before the call and return the outcome at that edge; do not smuggle it through an exception.
- A specification proves the outcome that was returned. For a fault that must reach the caller, assert that it arrives unchanged; never assert that something throws in place of a refusal.

Enforced by `CRARCH0027` and `CRARCH0028` where the C# analyzers run, and by review elsewhere (`cratis-code-review`). C# outcome types: `cratis-engineering-csharp-conventions`.

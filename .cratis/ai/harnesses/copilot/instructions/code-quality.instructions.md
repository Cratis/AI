---
applyTo: "**/*.cs,**/*.ts,**/*.tsx,**/*.go,**/*.kt,**/*.kts,**/*.java,**/*.ex,**/*.exs"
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
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Code Quality

## Composition over Inheritance

- Never extend a concrete class to add or change behavior — inject a collaborator instead.
- Inheritance is acceptable only for framework integration points where a base class is part of a well-defined extension mechanism.

## Comments carry no issue or spec references

Code comments never cite issue numbers, PR numbers or spec sections; that context belongs in the commit message and pull request. A comment says why code is non-obvious.

## Single Responsibility Principle

- A class or method that requires a comment explaining what each section does is a sign it should be split.
- Methods longer than ~20 lines are a signal they are doing too much — extract collaborators or helper methods.
- If a type needs collaborators from two unrelated domains, question whether it has two responsibilities.
- Follow the [File Size Guideline](#file-size--200-line-guideline) below.

## Open/Closed Principle

- Prefer strategy interfaces over `switch`/`if-else` chains that grow over time.
- Design public APIs as contracts (interfaces/records) rather than concrete implementations.

## Separation of Concerns

- Keep domain logic out of infrastructure — domain types must not reference infrastructure or transport concepts directly.
- Keep infrastructure out of domain logic — handlers and domain types express intent; they delegate to collaborators for persistence, messaging, and I/O.

## Low Coupling

- Depend on abstractions, not on concrete implementations.
- Avoid reaching through an object to call methods on its dependencies — this is a sign of tight coupling.
- Limit the number of dependencies a single type takes — more than four or five is a signal it is doing too much.
- Never reference types from unrelated features directly; go through a shared contract or event instead.

## High Cohesion

- Group code by feature, not by technical role — everything for a behavior belongs together.
- If you find yourself writing methods in a type that use completely different sets of fields or dependencies, the type likely needs to be split.
- Utilities and helpers are acceptable only when the operations they provide are genuinely shared across features; otherwise, keep logic in the feature that owns it.

## File Size — 200-Line Guideline

- When a file crosses 200 lines, look for natural split points: a sub-concept that could become its own type, a behavior that could move to a collaborator, or a section that belongs in a different layer.
- Aim for files that can be understood in a single reading without scrolling.
- Instruction and documentation files follow the same principle — a guide over 200 lines usually contains multiple distinct topics that deserve their own files.

## Cross-Cutting Concerns

- Never write logging or authorization checks inside domain logic — apply them at the infrastructure boundary.
- Never duplicate error-handling or retry logic — centralize it in a pipeline, middleware, or decorator.
- When you notice the same infrastructural pattern appearing in two or more places, extract it into a shared cross-cutting mechanism rather than duplicating it.

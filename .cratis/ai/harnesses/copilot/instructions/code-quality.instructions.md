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
audience: public
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Code quality

- Keep code that changes together together: group by behavior in applications and by package ownership in libraries. Split at a natural responsibility boundary, never to hit a line or dependency count, and never break a cohesive slice to do it.
- Prefer composition; use a base class only as an intentional extension contract. Use a plain exhaustive branch for a closed set of alternatives and independent strategies only when variants are added independently.
- Keep domain decisions free of transport and storage. Apply authorization and logging at the boundary, and centralize repeated retry and error handling without hiding failures.
- Cross feature boundaries only through published contracts, so a feature's internals stay free to change; never reach through a collaborator for its dependencies.
- A suppression (`#pragma warning disable`, `[SuppressMessage]`, `eslint-disable`, `@ts-ignore`, `@ts-expect-error`, `# type: ignore`) names the rule and states why, in the same line. Never switch a rule off for a glob in the lint configuration: enable it where it holds with `files` and `ignores`. Fix the finding first; a baseline of existing findings may only get shorter.
- Time is kept in one place. A component or hook does not call `setTimeout` or `setInterval`; polling goes through the framework's observable queries or one shared, specified helper.
- Comments explain non-obvious reasons. Keep issue, PR and spec references in change history, not source, because they rot.

---
applyTo: "**/*.cs"
paths:
  - "**/*.cs"
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Code quality — C#

- Keep public result shapes stable. Use exhaustive switches for closed cases and strategies only when variants vary independently.
- Keep projections free of effects. Return work that must succeed before commit as a command operation; put durable effects in a reactor after commit.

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

# Code Health floor

For Tier A or maintained Tier B code, apply the policy in `.cratis/ai/rules/code-health-policy.txt` (standalone Pi: `code-health-policy.txt` in the announced rules directory) before shaping the change. Never refactor generated code. If CodeScene is unavailable, report it and continue.

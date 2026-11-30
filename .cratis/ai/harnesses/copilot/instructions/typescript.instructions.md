---
applyTo: "**/*.ts, **/*.tsx"
paths:
  - "**/*.ts"
  - "**/*.tsx"
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# TypeScript

- Never edit generated proxies, `node_modules` or build caches to clear an error, because the next generate or install overwrites them. Fix the source boundary and regenerate. See `cratis-arc-generate-proxies`.
- Never give a `.tsx` the same basename as a `.ts` in its folder: import resolution picks the `.ts`, often a generated proxy, and silently drops the component.
- Use `unknown` with explicit narrowing instead of `any` or double assertions, so the compiler keeps checking. Keep domain values typed until formatting them for display.

---
applyTo: "**/*"
paths:
  - "**/*"
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Verification discipline

Run the smallest fresh check that crosses the changed boundary and can disprove the change. Report command, exit status (not filtered output) and omissions; CI confirms later.

- Prove behavior, not artifact presence: no checksums, receipts, ledgers or ad hoc `verify-*` unless requested by workflow or user.
- If test cost may change, measure cold suite and focused loop before/after under comparable conditions; report both and fix slowdowns.
- Isolate parallel cases: no shared mutable state, fixed ports, paths, names or assumed order. Don't serialize to hide interference.
- Start a host, kernel, container or browser only for an owned contract, once per class or collection, not per fact. Escalate slow required harnesses; don't bypass them.
- Keep consumer-owned routing, E2E and service checks in the PR lane. Remove an assertion only after naming the owner's spec that catches the same regression.

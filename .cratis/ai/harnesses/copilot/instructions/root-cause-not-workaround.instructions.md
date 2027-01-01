---
applyTo: "**/*"
paths:
  - "**/*"
profile: cratis/engineering
audience: engineering
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Fix the fault where it is made, never work around it where it is seen

A workaround leaves the fault in place and teaches another part of the code to step around it. Do not write one, not as a stopgap, not with an issue, not with a removal date: a temporary workaround is forgotten and becomes permanent, unexplained, and wrong for everything that was not written to step around it. Where another rule allows a temporary exception, this one does not.

- **Name where the fault is made** (the writer, the projection, the contract, the deploy, a dependency) before writing anything, and change it there. A change that hides the symptom in the screen, query or report that happened to show it is not a fix.
- **Fix a data fault in the data.** Mark or correct untrustworthy stored values in the store, by one idempotent, specified change that reaches every reader. Follow the store's existing way of saying a value cannot be trusted (a column, a flag, an event) when it has one. A reader never carries a date range, a deploy time, a tenant or sensor list, or a version number to avoid an old incident, because the next reader will not know to do the same.
- **Readers know properties, not incidents.** What a reader may rely on is a property of the row, event or contract, stated the same for every row. The name of a past fault never appears in a query, view model, screen or message.
- **Leave no "remove after" code.** Nothing stays on the promise that someone deletes it later; if it must be deleted for the code to be right, the work is unfinished. When the cause cannot be fixed now, make a smaller change that is proper, or raise it as an issue and a conversation, and let the symptom stay visible until the cause is gone.
- **Fix one cause once.** A fault that reaches several readers is fixed at its source, never patched in each reader someone noticed.
- **Review by asking where the fault is made.** Return a change that filters, skips, clamps, rounds, retries, defaults or annotates around a fault instead of removing it. "Smaller", "quicker" or "safer to deploy" is not a reason to keep it.
- **Correct shared state forward.** Never reset, replay or roll back shared state to correct data; a correction is a new, recorded change that reaches the environment through its deployment pipeline.

Enforcement is review (`cratis-code-review`). For a partial or unknown failure that is reported as success, use `cratis-engineering-effect-boundaries`; for failures that keep recurring on one surface, use `cratis-engineering-regression-cluster`.

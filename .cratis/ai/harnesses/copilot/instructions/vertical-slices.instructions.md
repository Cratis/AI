---
applyTo: "**/*.cs, **/*.tsx, **/*.ts, **/*.kt, **/*.java, **/*.go, **/*.ex, **/*.exs"
profile: application
paths:
  - "**/*.cs"
  - "**/*.tsx"
  - "**/*.ts"
  - "**/*.kt"
  - "**/*.java"
  - "**/*.go"
  - "**/*.ex"
  - "**/*.exs"
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Vertical slices

Group by behavior, not by technical layer. Each slice has exactly one type:

- **State Change**: a command is accepted or refused and appends events.
- **State View**: events build a read model that queries expose.
- **Automation**: reacts to a committed event with a follow-up command or an outside call.
- **Translation**: turns input from outside our own facts into our facts.

Non-negotiables:

- **Layout.** `<Module>/<Feature>/<Slice>/` under one slice root: the source or package root, or the single artifact folder (such as `Features/`) an SDK's discovery and generator scan so the host stays outside it. Add no other wrapper or technical-layer folder; a single-capability application starts at `<Feature>/<Slice>/`. The namespace, package or module mirrors the path.
- **Renaming is a migration.** A namespace or package rename can change stored observer identities and Arc routes; never treat it as a plain file move.
- **One slice is one unit.** Its command, events, read model, reaction and screen live in its folder and ship with its specifications. Declare its backend artifacts in one `<Slice>` file unless the language needs a file per public type, so the slice reads and changes as one. Report a partly done slice as partial; never stub it.
- **Slices do not call each other.** Read another slice's published state or react to its fact; never invoke its handler or service. Compose through the command pipeline and propagate refusal.
- **Concepts stay home.** Keep a concept in its slice until another slice shares the meaning, then move it one level up (`cratis-fundamentals-name-value`).
- **Facts.** Append observed transitions, not repeated polls, to the history the fact belongs to. Guard a decision against concurrent writers, because a plain append does not protect what was read (`cratis-chronicle-protect-decision`). Keep confidential inputs out of causation.
- **Facts are not views.** Never append an event for a total, count or status label that existing facts and the clock already determine, such as overdue or past due: store the deadline, project the rest and compare at the query or screen. Record an expiry or status change as a fact only when the business treats it as a transition that changes rights or releases something, such as an expired invitation freeing its email address for reuse, and append it once, when the transition is decided. Record a fact once, either per item or as one event carrying the list, never both, and record the one decision that changed rather than a whole settings object. A refused command appends nothing unless the business must audit or react to the refusal. Keep the event source ID and the time it was recorded out of the payload; both travel with the event (`cratis-modeling-design-event-model`).
- **Projections fold; reactors act.** A projection has no effects, because rebuilds replay it. A reactor reads state through read models and acts by returning commands or events or by an outside call, never by reading or appending to the event log itself.
- **Backend before frontend.** Build the backend contract and its specifications first, then generate the client and build the screen from it.
- **Do not edit generated artifacts except Stage scaffold.** Change the owning contract or `.play` model and regenerate to avoid drift in slices and other generated outputs. Put hand-written extensions in `Customizations/`, outside Stage's render plan.
- **Edit Stage scaffold only when necessary**, such as adding a frontend dependency to `package.json`. Check for drift and preserve local edits before applying a full re-render, because full plans include scaffold files (`cratis-stage-render-slice`).
- **Specify each slice at its own boundary**, by slice type (`cratis-specifications-exercise-backend`). Place specifications as the language's spec rule says, never as test sources in an application project without test dependencies, which breaks its build.

Rules load by file pattern: apply `reactors` to any file that declares a reactor, whatever its name.

`cratis-platform-deliver-slice` delivers one slice, `cratis-platform-diagnose-slice` finds why one fails and `cratis-application-growth` reshapes modules as the application grows.

---
applyTo: "**/*Reactor.cs,**/Reactors/**/*.cs,**/*Reactor.ts,**/*Reactor.kt,**/*Reactor.java,**/*reactor.go,**/*reactor.ex"
paths:
  - "**/*Reactor.cs"
  - "**/Reactors/**/*.cs"
  - "**/*Reactor.ts"
  - "**/*Reactor.kt"
  - "**/*Reactor.java"
  - "**/*reactor.go"
  - "**/*reactor.ex"
profile: application
---
<!-- cratis-ai: generated Copilot instructions. Do not edit; rules/ is the source. -->

# Reactors

`cratis-chronicle-react-to-fact` teaches reactors per SDK; `cratis-chronicle-inspect-observer` diagnoses failed partitions and stops before any repair. Run an authorized retry or replay through `cratis-chronicle-cli-operations`, and only after diagnosis, because either can repeat a reactor's effects.

- Give every reactor an explicit, stable ID; the default comes from the type name, so a rename or move makes a new reactor that reruns all history.
- Start a new effect-producing reactor at the tail, or have it ignore older facts; its first catch-up is not a replay, so replay exclusion does not stop it.
- Exclude effect-producing handlers from replay, and still make every effect idempotent: exclusion does not stop retries or redelivery. Key each external call by the stable delivery identity plus an effect name, never an attempt number, for the receiver to deduplicate.
- Return follow-up events or commands instead of appending to the event log yourself, so they belong to the delivery. Derive them from the event and stable state, never a fresh ID or the clock, so a redelivery produces the same output.
- Never swallow a failed effect; let it fail the partition so it retries visibly. Do not throw to reject malformed or refused input: record a failure fact, because failed partitions stall and enough of them quarantine the whole observer.
- Keep reactors stateless and shared dependencies thread-safe; partitions can run concurrently.
- Do not delete, revoke, bill or notify because a stored read model lacks something: it lags the log and reads empty while rebuilding, so decide from the events or on-demand state. Cap the subjects one unattended pass may act on and refuse an implausible count, so one bad input cannot sweep everything.
- Guard against reacting to what the reactor itself produced, or one input loops.
- Commands a reactor returns run without the caller's identity and run again on redelivery: make them idempotent, and when they need authorization run them as a system identity holding only the roles they need (`cratis-arc-authorize-request`).
- When a failure is recorded, move the workflow to a visible outcome at once, owned by one consumer (the existing state machine if any); a watchdog covers missing signals, not known failures. Correlate by attempt ID so a late failure from an earlier attempt cannot overturn the current one, and keep secrets out of public failure reasons.

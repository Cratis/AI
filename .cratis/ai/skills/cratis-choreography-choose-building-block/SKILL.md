---
name: cratis-choreography-choose-building-block
description: Use when a service that hosts Orleans, or has chosen Cratis Choreography, must decide how to build behavior that outlives a request - a job, a workflow, a state machine, a worker, operation history with undo and redo, live presence, a startup patch, a plain grain or a timer kept once in the cluster - or when reviewing whether an existing choice fits. Not for writing the chosen construct (follow the skill this one routes to), and not for an application without Orleans, which models multi-step processes with facts, reactors and a work-list read model (cratis-chronicle-react-to-fact).
---

# Choose a Choreography building block

## Contents

- Who this is for
- Choose by the shape of the problem
- When each one is wrong
- Combining them
- Questions that settle a close call
- Route to the owning skill

## Who this is for

Cratis Choreography is a C# library of building blocks on Microsoft Orleans: jobs, workflows, state machines, workers, operation history with undo and redo, live collaboration presence and startup patching, plus the silo hosting and storage they run on. It is for a service that already hosts Orleans or has deliberately chosen it. An application without Orleans builds on Arc and Chronicle and models a multi-step process, waits and deadlines included, with facts, reactors and a work-list read model (`cratis-chronicle-react-to-fact`); adding a silo only to get one of these blocks is rarely worth it.

TypeScript, Kotlin, Java, Go, Elixir and Python services do not host the blocks; they call the C# service that owns them. Only operation history and presence have a browser client (`@cratis/choreography`).

## Choose by the shape of the problem

Pick by the question the work has to answer, not by which block sounds most capable.

| The problem is | Use | Because |
| --- | --- | --- |
| A body of work that must not be lost, made of pieces that can run in parallel or in ordered stages: "did all of this get done?" | Job | It plans steps up front, runs each on its own grain, tracks progress, retries and resumes after a restart |
| A process that branches, waits for a person, a signal or a deadline, or fans out over items and joins | Workflow | The process is a versioned graph, and every run is rebuilt from its own journal, so it can be audited and survives restarts |
| One grain whose behavior depends on which state it is in | State machine | Each state names its legal transitions and its entry and exit work, so no method checks a status by hand |
| A grain whose state follows Chronicle events | Event-sourced state machine | The events stay the only source of truth; the grain derives its state from a read model |
| One long piece of work that must not block a grain's turn, and may be lost with the grain | Worker | It runs off the turn and hands back the result or the error |
| People must see what they did and undo or redo it as new, recorded operations | Operation history and undo/redo | Each logical action is recorded with the events it produced, and reversal is an explicit inverse command checked against current state |
| People on the same page must see each other's cursors and who is here | Live collaboration presence | A WebSocket hub keeps a roster per room, shared across replicas through a room grain |
| A release must change stored data once, before the new host takes work | Patch | It runs once per store, in version order, and an older host never patches a store a newer one already patched |
| Work that must happen on a schedule exactly once in the cluster, not once per replica | One grain with a grain timer, kept active | One activation exists in the cluster, so the work runs once however many replicas there are |
| Request-scoped logic, a cache, or an entity with a little state and no lifecycle | A plain Orleans grain | None of the blocks adds anything |
| One call | The call | |

## When each one is wrong

- **Job** - wrong when the next step depends on a decision, a person or a deadline: stages run in order, but there are no branches and no waiting for outside input. Wrong when nobody needs to observe, stop or resume the work; a hosted service is lighter. Steps run at least once, so protect external effects with idempotency at the receiver.
- **Workflow** - wrong when the steps are a straight list: a definition source, named capabilities and a journal cost more than a job. Wrong when the behavior belongs to one entity driven by its own events; that is a state machine.
- **State machine** - wrong when the status carries no behavior; an enum is simpler. Wrong when a transition runs long work, because entry and exit run on the grain's turn: start a job or a worker from the state and let it report back.
- **Event-sourced state machine** - wrong when the grain must decide rather than follow, and for work that must happen exactly once per event, because an event can be delivered again.
- **Worker** - wrong when the work must survive a restart, retry or report progress; that is a job step. It keeps no persisted state and has no concurrency cap.
- **Operation history** - wrong as a substitute for the event log or an audit trail: it groups actions for undo and redo, and its event sequence numbers are references, never proof that a reversal is safe.
- **Presence** - wrong when a durable record of who did what is needed (append events or operations), and wrong for merging concurrent edits (that needs a collaborative editing engine). It is best-effort and in memory.
- **Patch** - wrong for a schema your database tooling owns, for work allowed to take hours (a failing or slow patch blocks the host from starting; start a job from the patch instead) and for work that must run on every start (use a startup task).
- **Grain timer kept once in the cluster** - wrong when the work must survive a missed tick or run at an exact time; a grain timer stops when the grain deactivates, so something must keep it active, and nothing catches up the ticks it missed. Make missed work a job, or record it as pending.
- **Background service on every replica** - wrong for work that must happen once in the cluster: two replicas do it twice. Move it behind one grain.

## Combining them

The blocks are layered:

- A workflow node's work runs as a job, and a job step is a worker.
- A state machine can start a workflow when it enters a state; the machine becomes the run's subject.
- A patch can start a job for a long backfill, so the host does not wait for it.

## Questions that settle a close call

1. Does a person, a signal or a deadline decide what happens next? Then a workflow, not a job.
2. Must every piece be done, observed and resumable, with no decision in between? Then a job.
3. Does one entity's behavior depend on its own state? Then a state machine, and its long work is a job or a worker it starts.
4. Is losing the work on a crash acceptable? Then a worker or a plain grain; otherwise a job step.
5. Must it run once in the cluster? Then a grain, never a background service per replica.
6. Must it run once per store, at a release? Then a patch.

## Route to the owning skill

Each block is taught by the skill below; the profile `cratis/choreography` installs all of them.

| Block | Skill |
| --- | --- |
| Job, step, worker, plain or event-sourced state machine, silo hosting, jobs storage, recovery and placement | `cratis-orleans-jobs` |
| Workflow | `cratis-choreography-run-workflow` |
| Operation history and undo/redo | `cratis-choreography-undo-operations` |
| Live collaboration presence | `cratis-choreography-share-presence` |
| Startup patch | `cratis-choreography-apply-patch` |
| A plain grain: state, timers, reminders, placement, serialization, testing | `orleans` |

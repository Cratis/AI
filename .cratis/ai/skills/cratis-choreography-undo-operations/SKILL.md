---
name: cratis-choreography-undo-operations
description: Use when a C# service must record what each person did as logical operations and let them undo or redo their own actions as new, recorded operations checked against current state, with Cratis Choreography's operation history, and when a React screen must show that history with undo and redo controls. Not for correcting a recorded Chronicle event (cratis-chronicle-record-event), an audit trail of everything that happened (the event log is that), or choosing between building blocks (cratis-choreography-choose-building-block).
---

# Record operations and undo or redo them

## Contents

- What an operation is
- Default path
- Rules the engine follows
- Rules that keep undo safe
- Capability catalog
- Verify

Read `references/<language>.md` for the project's language: `csharp` for the backend (`.csproj`), `typescript` for the React client (`package.json`). Only the languages the project uses are installed.

## What an operation is

An **operation** is one logical user action, however many events it emits: renaming something is one operation and one event, deleting a hierarchy is one operation and many. The **operation history** records each operation with its scope, actor, kind, status and the event sequence numbers it produced. The **undo/redo engine** reverses and reissues an actor's operations as new operations, so the original history is never rewritten.

Scope, actor and kind are opaque strings you map your own identity onto: a scope is usually the document, model or board being edited; the actor is the signed-in person. Operations live in plain services, not grains; nothing in them depends on Orleans or Chronicle.

## Default path

1. **Define each undoable command** once at startup: its inverse command, built from the original command and an optional memento, and the rules, evaluated against current state, that say when undo and redo are allowed and why not.
2. **Implement the executor**: one host class that dispatches a command (forward, undo or redo) the way the service always does, and returns the event sequence numbers it produced, plus a memento when the inverse needs a value the command does not carry, such as the previous name.
3. **Register** the operations services and an operation history storage.
4. **Execute through the engine** instead of dispatching the command directly, so the operation is recorded. A blocked undo or redo is a normal outcome, not an error.
5. **Expose** history, undo and redo to the frontend over HTTP, taking the actor from the authenticated user, never from the request body.
6. **Show** the history and the controls with the React hooks, and tell the client when a forward operation was made outside it.

## Rules the engine follows

- **The latest operation is never skipped.** If it is blocked, the outcome says why, and an older operation is left alone.
- **Reversal is new activity.** An undo is a new operation targeting the original, with its own events; the original becomes undone. A redo is a new operation too.
- **A multi-event operation is one unit**: one inverse command, one undo operation.
- **A new operation clears the actor's redo stack.** Other actors' operations do not, but they can make a redo ineligible through its rule.
- **Redo reissues the original command** after its rule passes, unless a redo builder is defined. It never replays event payloads.
- A throw while recording marks the operation failed, keeps the references already made, and rethrows.

## Rules that keep undo safe

- **Write the inverse explicitly.** The engine never infers one from events.
- **Check undo and redo against current state**, read through the services the rule receives, so an unrelated later change does not block an undo and a conflicting one does. Give every rule a reason a person understands.
- **Treat event sequence numbers as references for display and linking only.** They never prove a reversal is safe.
- **Store history durably for production.** Only an in-memory history storage ships; implement the storage contract over your own database, or every restart forgets what can be undone.
- **Authorize history, undo and redo on the server**, and scope them to the tenant: the scope and actor come from the request context, never from what the client sends.
- **Commands, mementos and outcomes serialize with System.Text.Json**, so keep them plain records.

## Capability catalog

**Backend**

- Operation history: record (scope, actor, kind, work that associates event sequence numbers), begin, associate events, complete (optional memento), fail (reason), transition (status), get for scope (optional actor, in order), get latest.
- Operation statuses: started, completed, failed, undone, redone, discarded. Roles: forward, undo, redo.
- Definitions: define a command (optional kind; defaults from the command type), undo with (sync or async inverse), can undo when (sync or async rule, reason), redo with (sync or async), can redo when (sync or async rule, reason); find by kind or command type.
- Rule context: the command, the recorded operation, the host's services, the memento.
- Executor (host-implemented): execute a command with the operation id, scope, actor, kind, role and target; result success (event sequence numbers, optional memento) or failure (error).
- Engine: execute (scope, actor, command), undo, redo, history with can-undo, can-redo and blocked reason. Outcomes: succeeded, blocked (with reason), nothing to undo, nothing to redo, failed.
- Registration: operations services; in-memory history storage; your own history storage (append, update, get, get for scope and optional actor).

**React client** (`@cratis/choreography`)

- History client over a transport: get history, undo, redo, notify changed, on changed.
- HTTP transport: base URL, headers (for example a bearer token), and three routes the host maps: `GET history?scope=&actor=`, `POST undo`, `POST redo`.
- Custom transport: any object implementing the transport contract, optionally with a subscribe for a push channel.
- History hook: items, loading, refreshing, error, next undo and next redo (with blocked reason), can undo, can redo; options for poll interval and enabled.
- Undo and redo hooks: execute, pending, outcome, error, reset, and an outcome callback. A blocked request is an outcome; error is only for a request that could not complete. A request in flight is not sent twice.

## Verify

Specify each definition's rules directly: an undo allowed when state still matches, blocked with its reason when a later change conflicts, and a redo blocked after state moved. Through the engine with in-memory storage, assert that undo records a new operation and marks the original undone, that a new forward operation discards the redo stack, and that the latest blocked operation is not skipped. On the client, assert that a blocked outcome shows the reason and that the history refreshes after undo.

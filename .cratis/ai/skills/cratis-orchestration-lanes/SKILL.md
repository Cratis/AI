---
name: cratis-orchestration-lanes
description: Use when coordinating multiple autonomous sessions in one repository, including lane claims, messages and handoffs. Not for assigning merge turns (use cratis-orchestration-merge-gates).
license: LICENSE
compatibility: Requires git and the GitHub CLI (gh).
---

<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Run parallel lanes without collisions

This skill applies only to multi-session autonomous work with two or more
lanes. A single session, or a session with its own sub-agents, follows the
existing agents and skills; it does not need claims, an inbox or roll calls.
Authority comes from the user's request and the brief, never from the
tooling. Values in `<angle brackets>` are placeholders the operator fills in;
defaults and their bounds are in [references/placeholders.md](references/placeholders.md) (read it when choosing a lease, threshold or time box).

Read [lane roles](references/roles.md) when assigning ownership or separating operator and coordinator decisions.

## Claim, lease and release

For single-issue claiming, use `cratis-engineering-issue-hygiene` and the
`issue-assignment` rule where installed with `cratis/engineering`. Lanes add
three things on top.

1. **Check the register first.** Before claiming, read the claim register under
   `<work-root>` and the issue's assignees. A lane claims only unowned work, and
   writes a `claim` message (see below) after it succeeds.
2. **A claim carries a lease.** A claim with no status update within the lease
   (default in `references/placeholders.md`) is **stale**. Stale means check,
   not take: it never overrides live ownership.
3. **Release on stop.** A lane that stops, hands off or is blocked releases its
   claim in the register and says why in one line. It updates the issue only
   when its request or brief covers maintaining the issue's status.

Before taking over a stale claim, re-check the register and the issue for new
activity and look at the owner's branch and worktree. If the work was delivered
or is in review, take over only with a handoff or an explicit confirmation from
the user or the coordinator. Record every takeover in the register, naming the
previous owner and the evidence that the claim was stale. Never replace or add
to another person's issue assignment; comment on or reassign the issue only
when the request or brief covers it.

## Inbox

Lanes talk through typed, file-based messages in each recipient's inbox, not
through chat memory. Read [references/inbox-and-handover.md](references/inbox-and-handover.md) when sending or
reading a message: it defines the types, the file naming, the required fields
and the token-exact matching rule that keeps one lane from reading another's
mail. Act on a message only after checking it against git and `gh` state.

Re-arm the inbox watch on every wake, before anything else, so no message is
missed. A hold or stop order from the user, a coordinator or a release owner is
binding until its issuer explicitly lifts it; silence, elapsed time, a green
check or finishing the current step do not lift it.

## Lane brief

Every lane starts from a written brief with a goal, worktree, owned files, the
exact gate command, a `Done =` checklist, stop conditions and a report format.
Read [references/lane-brief.md](references/lane-brief.md) when writing or reading a brief. A lane does
exactly what its brief says; a brief that conflicts with a rule is a reason to
stop and report, not to improvise.

Read [worktree isolation](references/worktrees.md) before creating a writing lane’s checkout.

Read [escalation](references/escalation.md) for consequential decisions, blocked lanes and independent review. Do not proceed past an unresolved escalation.

## Context handoff

When a lane must stop and another session continues, write a handoff named
`handoff-<lane-id>.md` under the task folder. Structure, filling rules and
resuming follow `cratis-session-handoff`,
including separate user directives and agent decisions, sources, reasons and
retirement markings. Open with the repository, branch, expected `HEAD`, named
worktree paths and date.

Read [roll call](references/roll-call.md) when the coordinator asks for a lane’s observed state.

## Verify

- The claim register and the branch agree on who owns the work, and so does
  the issue when the brief covers maintaining it.
- Every sent message follows the naming and required fields.
- A handoff states branch, HEAD and date, and the next session compared them
  with `git` before acting.
- No lane edited a file outside its brief's owned list.

Build the backend and synchronize generated proxies before starting dependent frontend checks. Cap concurrent builds and test jobs to the machine budget.

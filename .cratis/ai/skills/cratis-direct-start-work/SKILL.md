---
name: cratis-direct-start-work
description: Use when planning new work in Cratis Direct and choosing its level - a story for an outcome needing several independently shippable slices or more than one repository, a single issue for one clear shippable change, or a task for a step inside an issue that already exists - when recording it so Cratis Direct plans and delivers it, and when a request asks to mark a story ready, start its delivery, or do something to a story that no Direct tool offers. Not for operating on an existing governed issue (use cratis-engineering-work-in-direct).
license: LICENSE
compatibility: Requires an MCP client signed in to the Cratis Direct server.
---

<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Plan new work in Cratis Direct

Selecting `cratis/direct` opts the repository into this workflow; seeing the skill or having a connection does not. Ask the person when the outcome, organization or repository is unclear, rather than guessing. Direct holds only what its tools carry: when its catalog lists no tool for what was asked, say Direct has no such capability rather than hedging, and offer what the catalog does carry.

## Choose the level

| Level | Choose it when | Who creates it | What reaches the provider |
|---|---|---|---|
| **Story** | The outcome needs several independently shippable slices, spans more than one repository, or needs shaping before anyone can name the issues. | This session creates and shapes it; a person marks it ready, and start follows that mark. | Nothing until its issues are filed; the issues are what get published. |
| **Issue** | The work is one clear, shippable change. Most work is an issue: file it directly and add no story. | This session files it, standalone or linked to a story it found. | The issue, shortly after Direct records it. |
| **Task on an issue** | It is a step inside an issue that already exists. | Direct records the tasks returned with a plan; a person approves them. | Nothing: a task stays inside Direct. |

Unsure between an issue and a task for a step inside existing work? Choose the task: it stays in Direct and costs nothing to undo. Being asked for a run of separate issues does not change the level: when the outcome meets the story conditions, record the story first with a verifiable **Done when**, say its issues go under it and readiness is theirs, and file no issue not linked to it. A story reaches no provider and costs nothing to drop, so a refusal given before it exists is not a refusal of it: record it, show it, and file a loose run only if the person still wants one, saying then that nothing will trace those issues to the outcome. Read [levels of work](references/levels.md) when the level is unclear or a search came back empty.

## Default path

Steps 1 and 2 hold at every level; steps 3 to 5 record and follow a story.

1. **Connect.** Connect the `direct` MCP server with the person, following the connection step in [Work in a repository that Cratis Direct governs](../cratis-engineering-work-in-direct/SKILL.md), whose tool catalog is the whole surface. A missing story tool or `insufficient_scope` means approving `story.read` and `story.write` again. Done: the organization is confirmed and a story search returns.
2. **Search first.** Search for work that already covers the outcome before creating anything, and extend what you find instead of starting a parallel story or issue. A match the person reports counts as found: read it and extend it, rather than re-deciding whether it exists. [Levels of work](references/levels.md) holds the search tools and what each cannot find. Done: you have the handle of a match, or searched and found none.
3. **Record the story.** Use `direct_story_create` with `title`, `repositories`, `harness`, `session`, `idempotencyKey` and a `description` stating the problem, the slices and a **Done when** someone can verify. Omit customer names and secrets; revise with `direct_story_update`. Done: `direct_story_get` with the returned `handle` as `story` shows the description.
4. **Hand off readiness and start.** Marking a story ready is the person's, however urgent the request: run `direct_story_ready_preview`, report it, give them its link, and never claim to have made the mark, which MCP refuses and nothing works around. This session may file and link a further issue onto a story with `direct_story_file_issue`; Direct's planning agent fills a ready story's issues, and a journey starts only after their mark. Done: the person has the story and knows marking ready is theirs.
5. **Follow progress.** Read the story, its issues, an issue's journey and what waits on the person with the tools [levels of work](references/levels.md) names. No status is a dispatch. Done: you can name what waits and who must act. Implement only work Direct hands out, then with `cratis-engineering-work-in-direct`.

## One issue without a story

For one clear, shippable change, file an issue with `direct_issue_file`, always passing `repository`, and resolve returned duplicate candidates before filing. If the person asked to start governed work, use `direct_journey_start` and report any hold or approval handoff. Filing is not permission to implement locally.

## Steps inside an issue

A step inside an issue that already exists is a task on that issue, never a second issue. A task takes no provider reference and is never published, so it costs nothing to add or undo. No `direct_` tool creates, lists or reads a task, so return the tasks with the plan the dispatch asks for, or ask the person to add them in Direct. Keep credentials and personal data out of task text.

## When the work needs a decision or an answer

Use `direct_decision_propose` for a product decision and `direct_question_ask` for a question a person must answer. A proposal binds nothing until a person accepts it; `returned` means sections are missing. Return the handle and what waits.

## Done when

The work sits at the level the table names, a story carries a verifiable **Done when** and leaves readiness and start to the person, nothing claims a capability Direct lacks, and no implementation started outside work Direct handed out.

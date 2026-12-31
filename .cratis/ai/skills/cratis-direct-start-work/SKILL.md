---
name: cratis-direct-start-work
description: Use when planning new work in Cratis Direct and choosing its level - a story for an outcome needing several independently shippable slices or more than one repository, a single issue for one clear shippable change, or a task for a step inside an issue that already exists - and when recording it so Cratis Direct plans and delivers it. Not for operating on an existing governed issue (use cratis-engineering-work-in-direct).
license: LICENSE
compatibility: Requires an MCP client signed in to the Cratis Direct server.
---

<!-- Copyright (c) Cratis. All rights reserved. -->
<!-- Licensed under the MIT license. See LICENSE file in the project root for full license information. -->

# Plan new work in Cratis Direct

Selecting `cratis/direct` opts the repository into this workflow; seeing the skill or having a connection does not. Ask the person when the intended outcome, organization or repository is unclear, rather than guessing or implementing while you wait.

## Choose the level

| Level | Choose it when | Who creates it | What reaches the provider |
|---|---|---|---|
| **Story** | The outcome needs several independently shippable slices, spans more than one repository, or needs shaping before anyone can name the issues. | This session creates and shapes it; a person marks it ready, and start follows that mark. | Nothing until its issues are filed; the issues are what get published. |
| **Issue** | The work is one clear, shippable change. Most work is an issue: file it directly and add no story. | This session files it, standalone or linked to a story it found. | The issue, shortly after Direct records it. |
| **Task on an issue** | It is a step inside an issue that already exists. | Direct records the tasks returned with a plan; a person approves them. | Nothing: a task stays inside Direct. |

Unsure between an issue and a task for a step inside work that already exists? Choose the task, because it stays in Direct and costs nothing to add or to undo. Read [levels of work](references/levels.md) before creating anything when the level is unclear or a search came back empty.

## Default path

Steps 1 and 2 hold at every level; steps 3 to 5 record and follow a story.

1. **Connect.** Connect the `direct` MCP server with the person, following the connection step in [Work in a repository that Cratis Direct governs](../cratis-engineering-work-in-direct/SKILL.md). If a story tool is missing or returns `insufficient_scope`, have the person sign in again and approve `direct:mcp:story.read` and `direct:mcp:story.write`, and `direct:mcp:decisions.propose` to propose a decision. Done: the intended organization is confirmed and a story search returns.
2. **Search first.** Search for work that already covers the outcome before creating anything, and extend what you find instead of starting a parallel story or issue. [Levels of work](references/levels.md) holds the search tools and what each cannot find. Done: you have the handle of a match, or searched and found none.
3. **Record the story.** Use `direct_story_create` with `title`, `repositories`, `harness`, `session`, `idempotencyKey` and a `description` stating the problem, the independently shippable slices and a **Done when** someone can verify. Omit customer names and secrets. Revise with `direct_story_update`. Done: `direct_story_get` with the returned `handle` as `story` shows the description, even if search has not caught up.
4. **Hand off readiness and start.** `direct_story_ready_preview` reports whether the story can be marked ready and gives the link the person uses; ask them to mark it ready once they judge it shaped. MCP refuses that person-only action; do not work around it. This session may file and link a further issue onto a story with `direct_story_file_issue`, and Direct's planning agent fills a ready story's issues. Once filing finishes, start the journey with `direct_story_start_journey` or ask the person to; it follows from their ready mark and is refused until every issue is filed. Done: the person has the story and knows marking ready is theirs.
5. **Follow progress.** `direct_story_get` reads the story, `direct_issue_list` with `story` its issues, `direct_journey_get` with `repository` and `issue` an issue's journey, and `direct_my_work` what is waiting on the person. No status is a dispatch. Done: you can name what is waiting and who must act. Implement locally only when Cratis Direct hands you the work; then use `cratis-engineering-work-in-direct`.

## One issue without a story

For one clear, shippable change, file an issue with `direct_issue_file` and always pass `repository`. Resolve any returned duplicate candidates before proceeding, calling again with a new idempotency key and a deliberate choice. If the person asked to start governed work, use `direct_journey_start` on that issue and report any hold or approval handoff. Filing, or asking for a start, is not permission to implement locally.

## Steps inside an issue

A task is a specific step within one issue, so a step is never a reason to file a second issue. A task lives only inside Cratis Direct, takes no provider reference and is never published. No `direct_` tool creates, lists or reads a task, so return the tasks with the plan the dispatch asks for, or ask the person to add them on the issue in Direct. Keep credentials and personal data out of task text, as for any Direct record.

## When the work needs a decision or an answer

Use `direct_decision_propose` for a product decision that surfaces and `direct_question_ask` for a question a person must answer. A proposal binds nothing until a person accepts it, and a `returned` result means sections are missing. Return the handle and say what is waiting.

## Done when

The work is recorded at the level the table names, a story carries a verifiable **Done when** and leaves readiness and start to the person, and no local implementation started outside work Cratis Direct handed out.

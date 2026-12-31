# Levels of work in Cratis Direct

Read this before creating anything when the level is unclear, or when a search came back empty.

## Story

Choose a story when the outcome needs several independently shippable slices, spans more than one repository, or still needs shaping before anyone can name its issues. Shaping means stating the problem, the slices and a **Done when** that someone other than the author can verify; a story whose issues nobody can name yet is a story, not a reason to wait.

A story carries no provider artifact. Nothing is published until its issues are filed, and the issues are what the provider ever sees, so revising a story's title or description costs nothing outside Direct.

Create with `direct_story_create` (`title`, `repositories` of 1 to 20 tracked `owner/name` handles or repository IDs, `harness`, `session`, `idempotencyKey`, optional `description`) and revise with `direct_story_update`. Read it back with `direct_story_get` using the returned handle as `story`, because search can lag a story that was just created. Use a new idempotency key for each intended change and reuse one only to retry the identical call.

## Issue

Choose a single issue when the work is one clear, shippable change. Most day-to-day work is an issue; no story is needed and adding one hides the work behind a readiness step nobody asked for.

File with `direct_issue_file` and always pass `repository`: an issue filed without one belongs to no repository and is not published. `ifDuplicate` decides what happens when likely duplicates exist:

- `ask`, the default, files nothing and returns up to five candidates.
- `link` returns the best existing match without filing, and is refused when there is none.
- `file` files anyway.

After `ask`, read the candidates and call again with a new idempotency key and a deliberate choice. Never file a parallel issue alongside a candidate that already covers the change.

## Task on an issue

A task is a specific step within one issue that already exists. Tasks live only inside Cratis Direct: a task takes no provider reference and is never published, so it is cheap to add and to undo. That is why an unclear choice between an issue and a task, for a step inside work that already exists, settles on the task.

No `direct_` tool creates, lists or reads a task. A session therefore describes the steps and returns them with the plan its dispatch asks for, or asks the person to add them on the issue in Direct; it never invents a tool name for them. A step is never a reason to file a second issue. Task text is internal, and still carries no credentials, personal data or local paths.

## Search before creating

- `direct_story_search` takes `repository` and literal title `text`, so try the words a person would use for the outcome and follow `nextCursor` before concluding there is no match. It matches title text only, and can lag a story that was just created, so an empty result is not proof that no matching work exists.
- `direct_issue_list` lists the issues of exactly one `story`, `delivery` or `journey`, and listing a story's issues also needs `story:read`. There is no repository-wide issue search, so a standalone issue's duplicate check happens inside `direct_issue_file`.
- When a search returns a match, read it with `direct_story_get` and extend it: file the new slice onto that story with `direct_story_file_issue` (`story`, `title`, `harness`, `session`, `idempotencyKey`, optional `body` and optional `repository` belonging to the story) rather than starting a parallel story or issue.

## Follow progress

`direct_story_get` reads a story, `direct_issue_list` with `story` its issues, `direct_journey_get` with `repository` and `issue` an issue's journey, and `direct_my_work` what waits on the person. None of them is a dispatch to implement.

## What stays with a person

Marking a story ready, giving a verdict, approving what planning files, and the start that follows a ready mark all stay with a person. `direct_story_ready_preview` reports whether a story can be marked ready and where the person marks it; it never marks it ready. `direct_story_start_journey` is refused for a story that is not ready, is parked, or still has issues to file. When a tool refuses one of these, report it and wait; do not work around it.

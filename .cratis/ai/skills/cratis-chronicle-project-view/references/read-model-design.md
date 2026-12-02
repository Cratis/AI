# Purpose-built read models

A read model answers one question for one consumer. When screens, queries or automations need different things from the same facts, give each its own read model and let each project only what it uses. Sharing one wide model is the common mistake: every consumer pays for every field, the projection grows a mapping for each field any consumer ever wanted, and nobody can tell which fields are still read.

## Choose

| The consumer | Shape the read model |
|---|---|
| A list or table | Flat row: the columns shown, the filters and the sort key. No collections, no history. Derive time-dependent values (a status "as of now") when read, never store them. |
| A details page | One rich document for one key: the fields shown, plus child collections the page lists. |
| A dashboard or count | Counters and totals (count, add, dictionary entries per category), not rows. |
| A command or decision | The smallest state the decision needs, read by key; often passive or folded from the stream, never a display model. |
| An automation or scheduler | A to-do shape: only what the trigger needs (what is due, when, for whom). |
| History or "as of" | Fold the event stream on demand; do not materialize a view per point in time. |

## Do

- Name the read model for its question (`CredentialListing`, `CredentialDetails`, `CredentialsDue`), not for the entity.
- Start from what the consumer reads, not from the events. Add a field only when something reads it; delete a field when nothing does.
- Give each model its own projection. Two models over the same events is normal and cheap; the kernel runs each once per event.
- Let a model have the same field names as the events it maps so AutoMap does the copying; map explicitly only where names or sources differ.
- Keep derived-at-read values out of the projection: elapsed time, "active/expired", relative dates, display names of other aggregates.
- Keep facts, not presentation, in the model: store the datetime, format it where it is shown; store the event, not its sentence.
- Check for dead fields in review: search for readers of each field across queries, pages, commands and schedulers.

## Do not

- Do not add a field "in case" or because a sibling screen wants it; make that screen's own model.
- Do not share one model between a list that must stay light and a details page that wants history.
- Do not make a command read a display model: decisions use a guarded read of their own state (`cratis-chronicle-protect-decision`).
- Do not store secrets or values derived from them in any read model.

## Checks

- Every field of the model has a reader, named in review.
- The list model has no collection field; the details model has no field only the list reads.
- Two consumers that need different fields do not share a model.

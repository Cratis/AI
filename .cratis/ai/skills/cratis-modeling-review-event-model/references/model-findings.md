# Model findings

Names are illustrative: a training provider registers attendees, enrolls them on courses and sends a welcome email.

## What does the fact tell its consumers?

**Registration or correction?** If `AttendeeUpdated` is the only clue, ask how a consumer tells a new registration from a spelling correction. If it must compare snapshots or guess from the changed properties before sending a welcome, it can welcome someone after a correction. Identify the business act and record the values that explain it (`cratis-modeling-design-event-model`). A correction may concern a single property; the suffix alone proves nothing.

**Request or result?** If recording `RegisterAttendee` makes the Attendees list show an attendee even when registration is refused, the list counts requests as successes. Record `AttendeeRegistered` on acceptance (`cratis-chronicle-record-event`). Receipt of a request is itself a fact only when receipt, not registration, is the outcome.

**Display total or business value?** If a separate "attendee count changed" fact exists only for a count already derivable from registrations, the two counts can disagree. Derive the total in the view (`cratis-chronicle-project-view`). Keep a price actually agreed or a measurement actually taken as a fact: recalculating it later is not evidence of what the parties agreed or observed.

**Fact data or entity copy?** Serializing the whole attendee on each edit leaves readers guessing which change mattered. If an `AttendeeId` property merely repeats the event source the fact was appended to, a mismatch leaves readers choosing between ids. Record the values that explain the fact and take this history's identity from the event context (`cratis-chronicle-record-event`). Keep another party's identifier when the relationship is part of the fact.

**Unread or duplicated payload?** A property that nothing reads, or an event whose property set matches an event produced by a different command, is a question, not a defect: ask which consumer needs the value, or whether the two events record different acts. Screenplay's `find-modeling-smells` surfaces these, together with commands that produce many distinct events and view properties fed by many events.

## Whose history changes?

**Collection mistaken for an instance.** If all attendees are appended to one event source `attendees` solely so they can be listed, a reader cannot select one attendee's history by its event source id. Address each attendee individually (`cratis-chronicle-record-event`) and project the collection. Sharing Chronicle's event log is normal; sharing the append address is the issue. A group that makes a collective decision may have its own history.

**Reference mistaken for a destination.** An enrollment fact carrying `AttendeeId` can feed several views, but it has not also been appended to the attendee's history. If a per-attendee enrollment limit relies only on facts addressed to the attendee, that decision misses the enrollment. Guard each decision on the histories it reads (`cratis-chronicle-protect-decision`), and commit separately addressed facts in one atomic batch when both must succeed together. A batch alone does not guard a read; extra views alone do not require extra facts.

## Can the slice deliver the promised result?

**Missing value origin.** Suppose the Attendees list promises a registration date, but no input, trusted context, prior fact or agreed derivation supplies it. Substituting the append time silently chooses a meaning. Ask whether the reader needs the occurrence time or a business date, trace its producer and mapping (`cratis-modeling-design-event-model`), or leave the date unresolved. In Screenplay, `screenplay lineage` or `trace-lineage` shows where the value comes from, and `--check field-origins` flags view fields nothing supplies. An input needed only to refuse a command need not appear in its event.

**Observation mistaken for follow-up.** If seeing the attendee in an external CRM counts as proof that the provider sent a welcome, a delivery failure disappears from the model. Distinguish inbound translation from local automation (`cratis-modeling-design-event-model`): `CrmContactSeen` establishes observation; a welcome request is a separate outcome, and neither is evidence of delivery.

**Whose decision do these cases test?** Different registration refusals can belong together. If correction cases require a different actor and intent, ask whether combining them grants registration rights to someone permitted only to correct spelling. Split for that consequence, not for the number of cases.

**One promise, independent requests.** If one click issues two sequential commands for an all-or-nothing decision, refusal of the second can leave the first committed. Model one decision with one commit for its facts (`cratis-modeling-design-event-model`), or describe the partial outcomes if the owner intends two decisions. Several actions on a screen, or alternatives that select only one command, do not imply partial execution. In Screenplay, bind the selected action (`cratis-screenplay-model-interaction`).

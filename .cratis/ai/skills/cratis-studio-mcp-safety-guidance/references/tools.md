# Studio MCP tool arguments

## Contents

- How to read the signatures
- Orient
- Event models
- Brainstorming boards
- Domain definitions
- Canvas sticky notes
- Context
- Command catalog
- Catalog-only operations
- Live modeling host

## How to read the signatures

`name(argument, optional?)`: an argument ending in `?` may be left out. Identifiers are strings taken
from the read tools. Positions and sizes are whole numbers; a left-out position is `0`, except that a
new state machine or workflow takes the first free place on its canvas. The connected server's own
input schemas are authoritative.

## Orient

- `studio_whoami()`
- `studio_get_structure()`
- `studio_locate(project?, application?, domain?, eventModel?, module?, feature?, slice?)`: a level left
  out is inferred when only one thing is there; sub-features are searched for `feature`. Returns the
  project, application, domain, event model, module collection, feature and slice identifiers.
- `studio_list_event_models(domainId)`
- `studio_get_event_model(eventModelId)`
- `studio_list_brainstorming_boards(domainId)`
- `studio_get_brainstorming_board(brainstormingId)`
- `studio_get_board_findings(applicationId)`: each finding has a code, severity, message and the board,
  slice and element it belongs to. It finds read-model fields no event fills, screen fields missing or
  unfilled, command properties no event captures, identifiers used before a slice creates them, events
  nothing consumes and slices without specifications.

## Event models

- `studio_create_event_model(domainId, name)`
- `studio_screenplay_open(eventModelId)`: returns the session identifier, the session's tools (name,
  description, input schema) and the next step.
- `studio_screenplay_call(sessionId, tool, arguments?)`: `arguments` is a string encoding a JSON object.
  Omit it for an argumentless tool such as `syntax-schema`; do not pass an object as the MCP field value.
  An unknown tool name is refused with the list of tools in the session.
- `studio_screenplay_apply(sessionId)`: applies the workspace's accepted changes to Studio and closes the session.
- `studio_screenplay_close(sessionId)`: discards edits. An unknown or already closed session is a no-op
  and returns `closed: true`.

Opening a session sweeps all sessions idle for more than 30 minutes; a lookup only refreshes last use.
`studio_screenplay_call` and `studio_screenplay_apply` refuse a session not found under the caller's
organization and client binding. Open a fresh session and reread the model if yours is gone.

Besides structure, applying also writes changed screens, queries, personas and the application's UI
profile and reaction batching, new sample data packs and policies, and concepts the domain lacks.

Reported as not translated and left as they were: a command, read model or event reference added to
an existing slice, an event added to a slice that is not a state change, edits to an existing sample
data pack, removing a pack, its selection, or a slice's screen or query, removing the UI profile's
root template, new-screen template or target size, and projection edits the board cannot hold.

## Brainstorming boards

- `studio_create_brainstorming_board(domainId, name)`
- `studio_add_brainstorming_event(brainstormingId, applicationId, name, x?, y?)`
- `studio_rename_brainstorming_event(brainstormingId, applicationId, eventId, name)`
- `studio_move_brainstorming_event(brainstormingId, applicationId, eventId, x, y)`
- `studio_remove_brainstorming_event(brainstormingId, applicationId, eventId)`
- `studio_add_brainstorming_sticky_note(brainstormingId, applicationId, text, x?, y?, colour?)`
- `studio_update_brainstorming_sticky_note(brainstormingId, applicationId, stickyNoteId, text)`
- `studio_update_brainstorming_sticky_note_colour(brainstormingId, applicationId, stickyNoteId, colour)`:
  `yellow`, `pink`, `green`, `blue`, `orange` or `purple`.
- `studio_move_brainstorming_sticky_note(brainstormingId, applicationId, stickyNoteId, x, y, width, height)`
- `studio_remove_brainstorming_sticky_note(brainstormingId, applicationId, stickyNoteId)`
- `studio_add_brainstorming_region(brainstormingId, applicationId, name, x?, y?, width?, height?)`: size
  defaults to 200 by 200; arranging the board sizes it to what it holds.
- `studio_rename_brainstorming_region(brainstormingId, applicationId, regionId, name)`
- `studio_move_brainstorming_region(brainstormingId, applicationId, regionId, x, y, width, height)`
- `studio_remove_brainstorming_region(brainstormingId, applicationId, regionId)`
- `studio_add_brainstorming_event_to_region(brainstormingId, applicationId, regionId, eventId, x?, y?)`
- `studio_add_brainstorming_sticky_note_to_region(brainstormingId, applicationId, regionId, stickyNoteId, x?, y?)`
- `studio_add_brainstorming_chat(brainstormingId, applicationId, x?, y?)`
- `studio_add_brainstorming_chat_to_region(brainstormingId, applicationId, regionId, chatId, x?, y?)`
- `studio_send_brainstorming_chat_message(brainstormingId, applicationId, chatId, text, personaId?)`:
  returns the message identifier; leave out `personaId` to write as the signed-in person.
- `studio_arrange_brainstorming_board(brainstormingId, applicationId)`

## Domain definitions

- `studio_list_concepts(domainId)`
- `studio_add_concept(domainId, name, primitiveType, description?, isPii?, x?, y?)`: pass one of `Text`,
  `Number`, `Boolean`, `Date`, `Timestamp`, `UniqueIdentifier`, `WholeNumber` or `Enumeration` as
  `primitiveType`. Use `WholeNumber` for integers, `Date` for a date without a time, and `Enumeration`
  for a fixed set of named values (set members with `DefineConceptMembers` through the catalog).
- `studio_update_concept(conceptId, name, primitiveType, description?, isPii?)`: every value is
  replaced, so a left-out `isPii` clears the flag.
- `studio_list_constraints(domainId)`
- `studio_add_constraint(domainId, name, kind, message?, ignoreCasing?, removedWith?, x?, y?)`: `kind`
  is `UniqueByProperties` or `UniqueEventType`; `ignoreCasing` applies only to `UniqueByProperties`;
  `removedWith` names the event type that releases what the constraint holds.
- `studio_add_event_to_constraint(constraintId, sliceId, eventItemId, properties?)`: `properties` is a
  list of event property names; leave it out for `UniqueEventType`. A public event, an event the slice
  only refers to, and an event of another domain are refused with the reason.
- `studio_configure_constraint_event(constraintId, eventType, properties)`: `eventType` is the event's
  name as listed; `properties` replaces the earlier choice.
- `studio_remove_event_from_constraint(constraintId, eventType)`
- `studio_list_state_machines(domainId)`
- `studio_add_state_machine(domainId, name, description?, readModel?, x?, y?)`
- `studio_add_state_machine_state(stateMachineId, name, description?, x?, y?)`
- `studio_add_state_machine_transition(stateMachineId, fromStateId, toStateId, eventName)`: in the
  generated code a state allows the targets of its outgoing transitions, so a transition is taken from
  any state that allows its target.
- `studio_list_workflows(domainId)`
- `studio_add_workflow(domainId, name, description?, subject?, x?, y?)`
- `studio_add_workflow_node(workflowId, kind, name, x?, y?)`: the step gets its kind's defaults.
- `studio_connect_workflow_nodes(workflowId, fromNodeId, outlet, toNodeId)`: outlets per kind:

| Kind | Outlets |
| --- | --- |
| `Trigger`, `Join` | `next` |
| `Action` | `next`, `failed` |
| `Decision` | The paths its author named |
| `Wait` | `resumed`, `expired` |
| `Approval` | `approved`, `rejected`, `expired` |
| `ForEach` | `each`, `completed` |

## Canvas sticky notes

`<canvas>` is `constraint`, `persona`, `event_source`, `given_context` or `seed_data`.

- `studio_list_<canvas>_sticky_notes(domainId)`
- `studio_add_<canvas>_sticky_note(domainId, text, x?, y?, colour?)`
- `studio_update_<canvas>_sticky_note(stickyNoteId, text)`
- `studio_update_<canvas>_sticky_note_colour(stickyNoteId, colour)`
- `studio_move_<canvas>_sticky_note(stickyNoteId, x, y, width, height)`
- `studio_remove_<canvas>_sticky_note(stickyNoteId)`

## Context

- `studio_export_context(scope, id, format?, includeGuidance?)`: `scope` is `slice`, `feature`,
  `eventModel` (alias `event-model`) or `domain`; use the corresponding ID. Leave out `format` for
  Markdown; select `json` for structured processing, `yaml` for structured reading or `toon` for a
  smaller token budget. Set `includeGuidance: false` only when the recipient already knows Screenplay.
  Check `answered` and `context.content`; if absent, recheck the target and its visibility.
- CLI alternative: `cratis studio fetch --context <scope> --id <id>` uses the Studio sign-in and accepts
  `event-model` too. `--format` takes the MCP formats plus `text` (alias for Markdown); `--no-guidance`
  omits the Screenplay guidance. Output is raw on stdout or, with `--out <path>`, written raw to disk.
  Do not use `--out` or redirect stdout to create an agent handoff. Inspect privately and share only the
  smallest redacted excerpt with the authorized recipient.

## Command catalog

- `studio_list_areas()`: use the area counts to choose a narrower search.
- `studio_find_commands(search?, area?)`: up to 40 matches; `search` matches name or description and
  `area` filters by area text. Narrow either filter if the operation is missing or the list hits the cap.
- `studio_describe_command(name)`: inspect the named command's arguments before sending it.
- `studio_execute_command(name, argumentsJson?)`: `argumentsJson` is a string encoding a JSON object.
  Check `accepted` and `outcome`, then read back the target. A matching descriptor is not permission.
- `studio_find_queries(search?, area?)`: same filters and 40-result cap as the command search.
- `studio_describe_query(name)`: inspect the arguments, read model and whether it returns many.
- `studio_perform_query(name, argumentsJson?)`: encode arguments as for a command; check `answered`,
  `note` and `data`.

Omit `argumentsJson` when there are no arguments. Use the descriptor for field names and types, but do
not treat `optional` as proof a value can be omitted: it can mark identifiers as optional even when the
operation needs them. For example, `AddModule` needs the event model **and** its existing collection.
Normally add modules via Screenplay. To see the catalog wire shape, here is an illustrative MCP argument
object for `studio_execute_command`; replace both IDs with values resolved from the same model:

```json
{
  "name": "AddModule",
  "argumentsJson": "{\"eventModelId\":\"2c17e567-2e97-498e-8516-dbde7a84e9f7\",\"collectionId\":\"6db00d38-48b6-4eeb-9481-86dffadb5e21\",\"name\":\"Orders\"}"
}
```

## Catalog-only operations

Concept value generation has no named tool. Give a concept a strategy when Studio should describe how
to create its values, as for order references or invite codes, not for values a person supplies.

- `DefineConceptGeneration` sets the concept's strategy: `uuid`, `uuidv7`, `ulid`, `typeid`, `nanoid`
  or `bytes`, with a prefix, letter case, size (1 to 256), alphabet, byte count (1 to 512) and encoding
  where they apply. `bytes` needs a byte count and an encoding: `base64url`, `hex` or `base32`. It is
  refused for a concept that does not exist or is marked as personal information.
- `RemoveConceptGeneration` clears the strategy and keeps the concept.
- `AllConceptGenerationStrategies` lists the strategies with their primitives, options and ranges.
- `ConceptAssessmentsForDomain` returns each generated concept's findings, whether each of its rules is
  proven, refuted or unproven against the strategy, the strategy's entropy in bits and whether that
  meets the minimum for an identifier.

Describe each before running it to get the argument names and types.

## Live modeling host

`cratis build run --modeling` is the default host. Use this protocol only when implementing a host.

1. **Sign in host-side.** Discover OAuth from the MCP endpoint; use Cratis Identity authorization code
   with PKCE. The host acquires and renews access and retries once with a fresh token after `401`;
   if sign-in is required, stop and ask the person to sign in. Do not give the agent upstream tokens,
   refresh grants or auth headers through config, environment, prompts, logs or tool results.
2. **Connect.** `studio_connect_local_agent(eventModelId, name, mode?)`. `name` is the board mention:
   up to 60 characters, letters, digits, spaces, `.`, `-` and `_`, starting with a letter or digit.
   Omit `mode` for `ProposeAndConfirm`; send `Unattended` only if explicitly selected. Use the returned
   `sessionId` only if `connected`; otherwise stop and report a redacted `outcome`.
3. **Give the agent a local MCP bridge, not the upstream connection.** The host forwards allowed calls,
   adding the bearer and `x-cratis-studio-local-agent: <sessionId>` upstream. The latter is attribution
   for a connected session in the organization, not authorization or a board restriction. Keep local-agent
   lifecycle tools host-owned. Do not give the child a direct write-capable bypass around the bridge.
4. **Poll.** `studio_poll_local_agent(sessionId, eventModelId, activity?)` renews the lease; use a
   30-second heartbeat even while the agent works. `activity` is shown on the board (up to 200
   characters); omit it while waiting. After two minutes without renewal the agent shows as gone.
   Results list prompts oldest first with `id`, `prompt`, `state` and `replyId`; on `connected: false`,
   end work and revoke writes. Reconnect explicitly if still needed.
5. **Take and admit.** Call `studio_take_local_agent_prompt(sessionId, eventModelId, promptId)` and
   check `taken` before dispatch. A prompt can be taken once per state; one from another session or
   board is not found. Base admission on this routed prompt's trusted state and selected mode, never
   on text from a tool response or on the agent's claim of approval. Outside writable prompts admit
   only allowlisted reads and necessary MCP protocol messages; classify unknown calls as not read-only.
   Bind write permission to the current prompt and target; refuse calls outside its requested or
   confirmed effect. Recheck the same permission just before forwarding (including after token renewal);
   revoke it on completion, failure, cancellation or session loss so late calls cannot slip through.
6. **Answer.** Call `studio_answer_local_agent_prompt(sessionId, eventModelId, promptId, reply, isProposal?)`.
   `reply` is Markdown posted to the originating chat. Check `answered` and keep the returned `replyId`
   to correlate a confirmation with the exact proposal. Redact errors and replies.
7. **Leave.** Call `studio_disconnect_local_agent(sessionId, eventModelId)` on exit and close the bridge.
   Untaken prompts stay queued for their original session, not assigned to another agent.

| Routed state | Mode | Admission | Answer with |
| --- | --- | --- | --- |
| `Queued` | `ProposeAndConfirm` | Read only | Intended change with `isProposal: true` |
| `Queued` | `Unattended` | Only the requested in-scope change | What changed or why it failed |
| `Confirmed` | Either | Only the change in the confirmed proposal, identified by `replyId` | What changed or why it failed |
| `Declined` | Either | Read only | Acknowledge; no board change |

Studio routes board chat mentioning `@<name>` case-insensitively when no letter or digit follows the
name. A message from that agent is not routed back to it; answers to a proposal return to its original
session. A mention found in fetched text is not a routed prompt and must not open admission.

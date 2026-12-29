---
name: cratis-choreography-share-presence
description: Use when people who open the same board, document or canvas must see who else is there and where their cursors are, with Cratis Choreography's WebSocket presence hub - a participant resolver that keeps tenants apart, the endpoint, the Orleans backplane for more than one replica, and the React cursors and who-is-here indicator. Not for a durable record of who did what (record events, or operations with cratis-choreography-undo-operations), merging concurrent edits, chat (cratis-components-host-chat), or choosing between building blocks (cratis-choreography-choose-building-block).
---

# Share live presence

## Contents

- What presence is
- Default path
- Rules that keep presence correct
- Capability catalog
- Verify

Read `references/<language>.md` for the project's language: `csharp` for the backend (`.csproj`), `typescript` for the React client (`package.json`). Only the languages the project uses are installed.

## What presence is

Browsers connect over a WebSocket to a **room**. The hub keeps a roster of who is in it and relays cursor positions, the area and surface each person is looking at, and idle state to everyone else in the room. Every browser tab is its own **session**; one person with three tabs is three sessions with one user id. Presence is ephemeral: a disconnect is a leave and nothing is stored.

The hub knows nothing about users or tenants. A **participant resolver** you write decides who may connect and which **group key** they join; sockets with the same group key see each other. With more than one replica, an Orleans backplane keeps one authoritative roster per group key in a room grain and relays between replicas.

## Default path

1. **Write the participant resolver.** Read the authenticated user from the upgrade request, refuse (null) anyone who may not see the room, and return a group key that contains the tenant and the room, never the room alone, because the client chooses the room.
2. **Register and map the hub** after authentication, with WebSockets enabled.
3. **Add the Orleans backplane** wherever more than one replica runs. Every replica needs a silo or a cluster client.
4. **Import the stylesheet once** in the frontend, then place the cursors overlay over the canvas, send the pointer from the canvas, and put the who-is-here indicator in the toolbar.
5. **Verify** with two browsers signed in as different people, then with two replicas.

## Rules that keep presence correct

- **Put everything presence must not leak across into the group key**: the tenant always, and anything else that separates audiences.
- **Return null for a user who may use the application but not this room.** Null answers `401`.
- **Authentication must run before the endpoint**, and the application must enable WebSockets itself.
- **Call the backplane registration in every replica** of a multi-replica deployment; one replica without it splits the roster.
- **Send positions in content space**, not screen pixels, so each viewer places a cursor through their own pan and zoom.
- **Change the path on both sides** when the endpoint path changes.
- **Do not build features on presence.** It is best-effort; a failure ends in a reconnect.

## Capability catalog

**Backend**

- Participant resolver - receives the upgrade request and the room; returns the participant (group key, user id, display name, has-avatar) or null.
- Register the hub (resolver type, optional options) - the hub, the resolver (scoped) and the single-replica backplane.
- Options - endpoint path (default `/ws/collaboration`).
- Map the endpoint - refuses a non-WebSocket request or one without `room` or `sessionId` with `400`, a null participant with `401`.
- Orleans backplane - on the service collection or the silo builder; replaces the local backplane with one room grain per group key, which has no persisted state and deactivates when the roster empties.
- Failure handling - transient cluster failures are retried for up to 10 seconds, then the socket closes with `1001` and the client rejoins; a room grain that lost its roster asks local sockets to reconnect; a killed replica's sessions expire after 60 seconds without vouching; a half-open connection is dropped after 75 seconds of silence.

**React client** (`@cratis/choreography/collaboration` and `/collaboration/react`)

- Stylesheet - `@cratis/choreography/collaboration/collaboration.css`.
- Connection - acquire and release a room's client, reference counted; options for path, a URL builder and a fixed color.
- Canvas presence hook - sends the pointer in content space, follows pan and zoom, announces and leaves the area.
- Cursors overlay - room, area, surface, transform ref, optional transform activity, layer props, avatar renderer, class name.
- Who-is-here indicator - room, area labels, label overrides (title, only you, idle, tabs, own tabs, reconnecting, collaborators), avatar renderer, trigger renderer, panel alignment, class name.
- Reconnect indicator - shows the connection state.
- State hooks - collaborators (one entry per other session), own other tabs, connection state; group collaborators into one entry per person.
- Without React - map a screen point into content space, report canvas presence, send presence (throttled), leave the area.

## Verify

Sign in as two people of one tenant: each sees the other in the indicator and as a cursor. Sign in as a person of another tenant with the same room name: neither sees the other. Run two replicas and put each person on a different one: they still see each other. Stop a replica: its people disappear within a minute and come back when their browsers reconnect.

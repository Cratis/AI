# Troubleshoot Lens against an Arc application

## Contents

- Install and browser support
- Identity
- Tenancy
- Roster
- Frontend detection
- Switch the active user or tenant
- Execute a command or query
- Availability
- Query diagnostics

## Install and browser support

- Lens is released to the Chrome Web Store as **Cratis Lens**. Chrome is the only
  browser it is released for.
- A copy loaded with **Load unpacked** and the store copy are two extensions. Keep
  one enabled, or both rewrite headers.

## Identity

Inspect the actual request for all three `X-MS-CLIENT-PRINCIPAL*` headers.
Lens builds an unsigned development principal, not a bearer token, a signed
forwarding credential or a sign-in session. If the headers arrive but no fixture
identity is resolved, check the unsigned development handler and its trust gate
in your SDK reference. If the app requires its usual sign-in or signed
forwarding, use that flow instead of trying to authenticate with Lens.

**Saved but no headers or reload:** **Saved** confirms storage, not installation
of the rules. Check for an error in the Lens extension service worker. Encoding
the principal can fail when a fixture's name, roles, claims or identity details
contain characters outside Latin-1; then Lens may leave old rules in place and
skip the reload, and popup actions can fail as well. Switch to an ASCII fixture
and verify the headers and resolved identity again.

## Tenancy

Check that the request carries `x-cratis-tenant-id` and that the host's resolver
uses it. The backend's `GET /.cratis/context` `tenantHeader` sets the header name. If the host uses a different
selector, use its normal tenant selection or configure header resolution in the
isolated development host. Even with the correct tenant id, membership or
endpoint authorization can still deny the request. See `cratis-arc-isolate-tenant`.

## Roster

When **Settings** shows no **Arc** entries:

- **Route missing**: a 404 from `/.cratis/users` or `/.cratis/tenants` counts as an
  empty list. Register development user and tenant providers on the host.
- **No providers**: a host without providers answers with an empty array.
- **User shape**: a user is imported only when it has a `microsoftIdentity` object
  with a non-empty `userId`; other shapes are skipped silently. A tenant needs an
  `id`; its `name` falls back to the id. Add skipped entries as **Custom**.
- **Import failed**: an error keeps the previous **Arc** entries instead of
  clearing them, so a stale list can hide a broken route. Request the route
  directly to see the real answer.

## Frontend detection

Lens runs a function in the page and looks for, in order:

1. an element with id `root` that carries React's fiber or container key;
2. a context value in that React tree with a `reconnectQueries` property, which is
   Arc's React context;
3. otherwise, a page path of the form `/projects/<guid>/application/<guid>`.

If the script fails or returns nothing, a `localhost` or `127.0.0.1` tab still
counts as Arc. A script that ran and found nothing is not overridden because the
tab is on `localhost`.

When none of these match, Lens probes `/.cratis/commands` and then
`/.cratis/queries` at the page origin. A successful JSON array from either counts
as Arc.

Without detection, Commands, Queries, Availability and Query Diagnostics stay
disabled. Hover the detection status in the popup header to see the selected tab,
the script status and the error. Lens inspects the active tab of the last-focused
window first, so open the popup from the application's tab.

The route probe above uses the page origin. Once detected, Lens uses the
configured API origin from the Arc context when it finds one, otherwise the
page origin. It discards the configuration's API path prefix. Check the popup's
network requests before adding a proxy. If the routes are only mounted under a
prefix, expose the discovery routes at the root of the selected origin for local
Lens use, or use the application client.

## Switch the active user or tenant

After a different selection is saved, the worker replaces the request rules,
removes `.cratis-identity` for the API and page origins, then reloads tabs at
those origins. The rules match by initiating domain (not port) if the page
origin is known, otherwise by backend host. With neither, Lens installs no rule.

- **Identity still unchanged:** check the request and the host as described in
  Identity. A matching request can still be rejected by the host.
- **Live query unchanged:** check the transport. Chromium's `xmlhttprequest`
  resource class can cover native EventSource as well as XHR and `fetch`. Lens
  also rewrites WebSocket handshakes and navigations on the page origin; a socket
  to another origin may get its identity from another mechanism. See `cratis-arc-diagnose-live-query`.
- **Wrong tenant data:** see Tenancy.

When a user or tenant becomes active without you choosing it: opening the popup on
a detected application imports the roster and, when nothing is selected or the
selection is no longer in the roster, makes the first entry active. That applies
its headers and reloads the tabs. Disable Lens to keep the application anonymous.

## Execute a command or query

**Wrong target.** Check the requested URL against the selected API origin and
catalog route. Lens uses `POST` with a JSON body for commands and `GET` with
route parameters for queries. Both carry the selected context headers.

**No payload form.** See Commands in the skill for the ordered schema lookups.
Lens reads the catalog's `payloadSchema`, then the fallback lookups. Without a
schema Lens sends `{}` and offers no raw JSON editor. Use the app
client for commands that require input (`cratis-arc-invoke-command`).

**A call failed but no details are visible.** Click the failure status icon to
show or hide details. Successful calls open results automatically. Commands
show validation, else payload, else messages; query result pagination only
pages through already-returned rows, not the server. Use the app client for
query-string arguments, server paging, sorting and live subscriptions.

**Empty trees while Settings works.** Catalog requests send neither context
headers nor cookies, while roster import can send both. Check the relevant
catalog URL anonymously for JSON. For SDK-specific discovery access, see your
SDK reference; do not relax a deployed host's configuration for Lens.

## Availability

- **Tools unavailable:** the structure or model route returned 401, 403 or 404 and neither call failed in another way. Check that the host
  supports and enables the development tools in your SDK reference and that the session may
  access them, then verify `/.cratis/structure` and `/.cratis/availability/model` at the selected origin.
- **A switch is ignored**: **Off** anywhere above a path wins over **On** below it.
  The tree shows where an inherited state comes from.
- **Overrides vanished**: they belong to this browser profile and origin; another
  browser or profile does not see them. Behind AuthProxy they live in its cookie.
- **Overrides refused**: the active rehearsal must allow overriding availability.

## Query diagnostics

Stock Arc React gives Lens an object whose snapshot method requires its receiver.
Lens calls that method without its receiver and swallows the error. No data does
not prove there are no active queries. Use `cratis-arc-diagnose-live-query` and
inspect the application's actual connections instead; other Lens tabs do not need
this snapshot.

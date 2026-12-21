---
name: cratis-lens-browser-extension
description: Use when installing Lens, switching development users or tenants, running commands or queries from the popup, or switching availability live. Not for production or shared environments, access-control design, or invoking commands from code.
license: MIT
---

# Lens browser extension

## Contents

- What Lens is
- When to use it
- How it behaves at runtime
- What the backend must provide
- Default path
- Capability catalog
- Safety
- Verify
- Related skills

## What Lens is

Lens is the Cratis developer browser extension, published to the Chrome Web Store
as **Cratis Lens**. It works against an Arc application running on your machine. From its popup you
act as a chosen development user and tenant, run the application's commands and
queries, and switch availability live. Query Diagnostics has limited frontend
compatibility. No Lens package runs in the application: Lens rewrites browser
request headers, calls Arc HTTP routes, and inspects the page for Arc context.

The popup has six tabs: **Context**, **Commands**, **Queries**, **Availability**,
**Query Diagnostics** and **Settings**. Commands, Queries, Availability and Query
Diagnostics are enabled only while the active tab is detected as an Arc
application. Context and Settings always work. Behind AuthProxy Lens cannot
switch user or tenant; it selects rehearsals only.

## When to use it

- **Use Lens** to see the running application as another user, role or tenant
  without signing in again. Also use it to run a command or a
  route-parameter query and read the raw outcome (validation, authorization,
  exceptions) or turn an audience or slice on or off and let the UI follow.
- **Diagnose live queries** with `cratis-arc-diagnose-live-query`, not an empty Lens
  diagnostics panel (see Query Diagnostics).
- **Use the application's own client** for a query with query-string
  arguments, paging or sorting. Lens sends none of these; see
  `cratis-arc-invoke-command`.
- **Use specs, not Lens,** to prove an authorization, tenancy or availability rule.
  Lens shows you one manual run and is not evidence that a rule holds.
- **In a Stage sandbox**, Stage's own **Acting as** picker switches users without an
  extension. For Lens to import users, Stage must be in development mode, have
  modeled users, and explicitly enable `Stage:Sandbox:Users`. Lens's explicit
  identity headers take precedence over the picker. See `cratis-stage-run-sandbox`.
- **Events, projections and observers** are out of scope; use Chronicle's own
  tooling.

## How it behaves at runtime

### Detection

When the popup opens, and when you click its detection status, Lens picks the
active `http`/`https` tab. If the last-focused window has none, it uses an active
tab in another window, then the most recently used inspectable tab. It then runs a
script in the page and decides, in order:

1. **Arc React context**: walks the React tree under the element with id `root`
   and looks for Arc's context. This is the normal signal for an Arc React frontend.
2. **Studio-hosted path**: a page path of the form
   `/projects/<id>/application/<id>` counts as Arc.
3. **Script could not run**: a `localhost` or `127.0.0.1` page counts as Arc.
4. **Route probe**: `GET /.cratis/commands`, then `GET /.cratis/queries`, on the page
   origin. A successful response whose body is a JSON array counts as Arc; each
   probe gives up after 3 seconds.

### Base URL

Lens checks the detected context's configuration in order: `baseUrl`, `apiBaseUrl`,
`apiSurface`, `apiSurfaceBaseUrl`, `baseUri`, `baseAddress`. It resolves the first
usable string relative to the page and keeps only its origin, dropping any API
path prefix. Otherwise it uses the page origin. Verify the origin before adding a proxy.

### Context headers

With an active user, Lens sets three headers on matching requests:

- `X-MS-CLIENT-PRINCIPAL-ID`: the user id.
- `X-MS-CLIENT-PRINCIPAL-NAME`: the user name.
- `X-MS-CLIENT-PRINCIPAL`: a base64-encoded JSON client principal. It holds
  `identityProvider` (`aad` when empty), `userId`, `userDetails`, `userRoles`
  (`authenticated` and `anonymous` when the user has no roles) and `claims` as
  `typ`/`val` pairs. Identity details and application properties are spread over
  this object. Use ASCII fixtures to avoid encoding and decoding failures.

With an active tenant, Lens sets `x-cratis-tenant-id` to the tenant id. When the
backend answers `GET /.cratis/context`, its `tenantHeader` sets the header name
(null sends none) and `replaceIdentityHeaders` stops the principal headers.

The headers are applied by browser request rules:

- **Request types**: Chromium's `xmlhttprequest` class covers XHR, `fetch` and can
  include native EventSource (SSE). Lens also rewrites WebSocket handshakes and
  navigations on the page origin. Check the actual request for live queries.
- **Initiated by the page**: with a page origin, matching requests from that host
  name (including subdomains and any port) get headers, regardless of destination.
- **Sent to the backend**: without a page origin, Lens rewrites requests sent to the
  backend host instead.
- **Neither known**: Lens installs no rules.
- **Lifetime**: one selection and rule scope per browser profile, not per tab.
  The rules stay after the popup closes and are reapplied on browser startup.

### Switching context

After a different user or tenant is saved, the background worker tries to do three things in order:

1. Lens replaces the header rules.
2. It removes the `.cratis-identity` cookie for the backend and page origins.
3. It reloads **every** open tab at those origins, including background tabs.

Reload lets the frontend resolve identity again. **Saved** confirms storage,
not successful rule installation or backend authentication.

A switch can also happen without you choosing. Each time the popup opens on a
detected application, Lens imports the roster. If no active user or tenant is set,
or the active one is no longer in the roster, Lens makes the first entry active
(custom entries come first). That applies its headers and reloads the tabs.

### Roster import

On a detected application, Lens fetches `GET /.cratis/users`,
`GET /.cratis/tenants` and `GET /.cratis/identity-details/schema`, with the
context headers and the browser's cookies. It merges the result with what you
added locally:

- **Arc entries**: imported entries are tagged **Arc** and are view-only. A
  successful import replaces them; a failed one keeps the previous ones.
- **Custom entries**: entries you add are tagged **Custom**. They survive any
  refresh, including failed or empty ones.
- **Missing route**: a 404 on any of these routes counts as empty.
- **User shape**: Lens imports a user only if it carries a `microsoftIdentity`
  object with a non-empty `userId`. It skips every other user shape without
  reporting it; add those users locally instead.

### Direct calls from the popup

- **Catalogs**: `GET /.cratis/commands` and `GET /.cratis/queries` are sent
  **without** context headers or cookies, so the catalogs must be readable
  anonymously.
- **Commands**: `POST <route>` with a JSON body and the context headers.
- **Queries**: `GET <route>` with `{name}` route segments filled in and the
  context headers.
- **Availability**: `GET /.cratis/structure` and `GET /.cratis/availability/model`
  with the context headers. Behind AuthProxy, overrides go to
  `POST /.cratis/availability-overrides`; a host reached directly in Development
  reads them from the `x-cratis-availability-overrides` header.

### Storage

The roster and the active selection live in the extension's local storage in the
current browser profile. They are not encrypted and not synced. The detected
application context lives in session storage and is captured again whenever the
popup opens.

## What the backend must provide

| Route | Lens uses it for | Needed when |
| --- | --- | --- |
| `GET /.cratis/commands`, `GET /.cratis/queries` | Detection probe, Commands and Queries trees | For catalog detection and browsing; readable without credentials |
| `GET /.cratis/users`, `GET /.cratis/tenants` | Roster import | Optional; Settings can hold a local roster |
| `GET /.cratis/identity-details/schema` | The identity-details form for a user | Optional |
| `GET /.cratis/structure`, `GET /.cratis/availability/model` (behind AuthProxy also `POST /.cratis/availability-overrides`) | Availability tab | Only for availability switching |
| The listed command and query routes | Execute commands and queries | When executing the operation |

- **Identity**: activate a host authentication path that accepts Lens's unsigned
  development principal. Rosters do not enable it. Lens cannot satisfy signed
  forwarding, obtain tokens or replace the application's sign-in.
- **Tenancy**: use `x-cratis-tenant-id` for tenant selection, not membership authorization.
- **Availability**: enable the host's development availability tools. The overrides
  belong to this browser: AuthProxy keeps them in a cookie, and a direct host reads
  them from a request header.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

Python applications use Arc for Python and the Chronicle Python client (`cratis-arc-select-backend-sdk`); this skill has no Python reference, so apply its steps to those APIs and name any gap.

## Default path

1. **Install** **Cratis Lens** from the Chrome Web Store
   (`https://chromewebstore.google.com/detail/cratis-lens/hfdpoljbaknodcgejjohafbfjejijklj`)
   into a Chrome profile used only for development.
2. **Prepare the isolated development host** using your SDK reference. Make the
   catalogs anonymously readable for browsing; configure unsigned development
   identity and header tenant resolution only if switching those contexts.
3. **Open the application tab**, then open the Lens popup from it. The header must
   not show the warning status, and **Commands** must be enabled. That is the
   detection signal.
4. In **Settings**, check that the **Users** and **Tenants** lists contain the
   imported (**Arc**) entries. Add **Custom** entries for anything missing.
5. In **Context**, choose the **Active user** and **Active tenant**. Finish any
   unsaved work in the application's tabs first, because they reload.
6. **Confirm at the backend**: check the resolved identity and tenant data. For
   example, select `dispatch-reader` and `depot-east` and check that a route-only
   `DeliveryStatus` query returns that depot's fixture data. Names are illustrative.
7. **Work** with Commands, Queries or Availability. Before you
   stop, press **Reset** in Availability and clear the active user and tenant.
   Opening the popup on the application again selects the first roster entry, so
   disable Lens when you need the application anonymous.

## Capability catalog

### Popup and detection

- **Tabs**: recalls the last tab; if disabled or missing, falls back to Context. Settings can stay selected without Arc detection.
- **Detection warning**: hover for tab selection, URL, script status, detection method, origin and errors; click to retry.
- **Save indicator**: **Saved** confirms storage only; hover **Not saved** for the error.
- **Navigation memory**: Commands and Queries restore expanded groups and selection.

### Context

- **Active user**: choose from the merged roster or clear to remove Lens's identity headers.
- **Active tenant**: choose from the merged roster or clear to remove Lens's tenant header.
- **Summary**: check current user and tenant before exercising the app.

### Settings: Users

- **List**: check the **Active** badge; view an **Arc** user with the eye icon, or edit or remove a **Custom** user.
- **Refresh**: re-import users and identity-details schema.
- **Add user**: create a fixture; **Save user** applies changes, **Cancel** discards them, **Close** dismisses a read-only view.
- **User id**: stable fixture identifier sent to the backend.
- **Username or identifier**: name sent in the forwarded principal.
- **Display name**: label for identifying the fixture in Lens.
- **Identity provider**: label the principal Azure Active Directory, GitHub, Google, Twitter or Facebook; this does not sign you in.
- **Roles**: enter comma-separated fixture roles.
- **Claims**: add or remove type/value pairs to exercise claim-based behavior.
- **Identity details**: edit application fields when the host supplies a schema; otherwise Lens shows a warning.
- **User image**: upload or remove an image to distinguish fixtures.

### Settings: Tenants

- **List**: check the **Active** badge; view an **Arc** tenant with the eye icon, or edit or remove a **Custom** tenant.
- **Refresh**: re-import tenants.
- **Add tenant**: create a fixture; **Save tenant** applies changes, **Cancel** discards them, **Close** dismisses a read-only view.
- **Tenant id**: value sent in the selection header.
- **Tenant name**: label for selecting a fixture.
- **Description**: annotate what the fixture is for.
- **Tenant image**: upload or remove an image to distinguish fixtures.

### Settings: Headers

- **Additional headers**: sent on every request to the app with the user and tenant headers; the panel shows the tenant header in use.
- **Arc headers**: headers from `GET /.cratis/context` are tagged **Arc**; edit one to override it (**Overridden**), reset it to the backend's value.
- **Add header**: enter a name and a value; a value may use `{user.id}`, `{user.roles}`, `{user.claims.<type>}`, `{user.details.<key>}`, `{tenant.id}` and the other listed variables. A header whose variable Lens cannot fill is left out.

### Commands

- **Browse**: select a command from the namespace tree to see its summary.
- **Search**: filter by case-insensitive label substring.
- **Refresh**: reload the command catalog.
- **Payload**: Lens uses the catalog entry's `payloadSchema` (Arc's stock catalog field), or tries schema lookups in order: `GET /.cratis/types/{type}`, `GET /.cratis/schema/{type}`, `GET /.cratis/schemas/{type}`, `GET /.cratis/types?type={type}`, with the type URL-encoded.
- **Schema editor**: supports nested objects, booleans, numbers, integers, comma-separated arrays, text and enum suggestions. Also used for identity details.
- **No form**: with no schema found Lens sends `{}` and has no raw JSON editor. Use the app client for such commands.
- **Execute**: sends a `POST` with the payload and context headers.
- **Status**: success uses `isSuccess` if present, otherwise HTTP 2xx; opens success details automatically, and the failure icon toggles details.
- **Result**: shows validation (field, severity, message), else payload rows, else messages including returned exception text.

### Queries

- **Browse**: select a query from the namespace tree to see its summary.
- **Search**: filter by case-insensitive label substring.
- **Refresh**: reload the query catalog.
- **Route parameters**: enter values for `{name}` placeholders; Lens URL-encodes them.
- **Perform**: sends a `GET` with context headers.
- **Status**: opens success details automatically; the failure icon toggles details.
- **Result**: a table of rows from the first recognized field (`data`, `result`, `items`, `results`, `value`, `payload`, `content`), or messages if no rows; pagination is local to that table.
- **Not supported**: query-string arguments, server paging, sorting and live subscriptions; use the app client.

### Availability

- **Audiences**: an **Auto**, **On** or **Off** switch for each audience the
  application declares.
  - **On**: every caller holds the audience.
  - **Off**: no caller holds it.
  - **Auto**: what the caller really belongs to.
- **Modules, features and slices**: a tree from the application structure, with an
  **Auto**, **On** or **Off** switch on each path. A path covers everything beneath
  it.
  - **Off** anywhere above a path wins.
  - Otherwise the nearest **On** at or above the path applies.
  - The tree shows where an inherited state comes from.
- **Slice parts**: hover over the count to see part kinds and full names.
- **Apply**: every change sends the complete override set, which replaces the
  previous one: behind AuthProxy Lens posts it to the proxy; otherwise it sends it
  as the `x-cratis-availability-overrides` header on every request.
  - The overrides apply to this browser only, not to other callers of the host.
  - The application's open availability sessions decide again, so its UI follows
    without a reload.
- **Refresh**: reloads the structure, the model and the overrides in force.
- **Reset**: clears every override. The button shows how many overrides are set.

### Query Diagnostics

Stock Arc React exposes a diagnostics object whose snapshot method needs its
receiver. Lens calls it without one and suppresses the error. An empty panel is
not evidence of no active queries; use `cratis-arc-diagnose-live-query` instead.
When the page supplies diagnostics Lens can read:

- **Snapshot**: polls every two seconds; **Refresh** samples now.
- **Updated**: local time Lens last accepted a snapshot.
- **Health badge**: **Healthy** requires all queries connected, a healthy cache and a connected multiplexer; otherwise **Degraded**.
- **Health**: check observable query status.
- **Transport**: identify the transport and connection state.
- **Multiplexer**: inspect shared connection and subscription state.
- **Cache**: inspect cache usage and health.
- **Ownership**: attribute subscriptions when the frontend tags queries with owner labels.
- **No data**: no readable snapshot; check the application's own diagnostics.

### Build from source

Only when working on Lens or testing a source change. Use the Node.js runtime
selected by Lens's build workflow, Yarn and Chrome. Run `yarn` in the extension's `Source/` directory.

- **`yarn build`**: writes `Source/dist`; disable the store copy, then use **Developer mode** → **Load unpacked** in `chrome://extensions`.
- **`yarn dev`**: rebuilds on changes; reload the extension after each rebuild.
- **`yarn ci`**: runs typecheck, tests and build for a source change.
- **`yarn build-package`**: builds then zips to `dist/lens-extension.zip` at the project root; needs `zip`.

## Safety

- **Permissions**: Lens asks for `storage`, `scripting`, `cookies`, request-rule
  permissions and access to all sites. That lets it present any identity to any
  origin it detects, delete cookies, and run scripts in pages. Keep it in a
  development-only browser profile.
- **Header reach**: matching requests from the detected host on any port can send
  fixture data to third-party APIs. Disable Lens before browsing other apps.
- **Header trust**: a host that trusts forwarded identity headers can be
  impersonated by anyone who can reach it. Enable that trust only on a host that
  nobody else can reach, never on a deployed one. Lens cannot make unsigned
  headers into credentials.
- **Commands are real**: running a command changes application state. Use
  disposable fixture data and check the target before you execute.
- **Overrides are per browser**: availability overrides follow this browser
  profile for that origin until you reset them.
- **Stored data**: the roster, claims included, is stored unencrypted in the
  browser profile. Use fixture identities, never real ones.

## Verify

- `chrome://extensions` lists **Cratis Lens** as enabled, once.
- On the application tab, the header shows no detection warning and **Commands**
  is enabled.
- Requested anonymously, `/.cratis/commands` returns a JSON array at the selected API origin,
  or the page origin when no API address was found.
- After a user switch, the application's tabs reloaded. The backend reports the new
  identity, not an anonymous caller and not the previous user.
- After a tenant switch, a tenant-scoped query returns the selected tenant's data.
- Availability is back on **Reset**, and the active user and tenant are cleared
  when you finish.

Read [troubleshooting](references/troubleshooting.md) when detection fails, a tab is disabled or
empty, the roster stays empty, a switch has no effect or happens unasked, a
command has no payload form, availability tools are missing, or diagnostics show no
data.

## Related skills

- `cratis-arc-authorize-request`: designing who may run what.
- `cratis-arc-isolate-tenant`: tenant resolution and isolation.
- `cratis-arc-invoke-command`: sending commands with payloads from code or HTTP.
- `cratis-arc-diagnose-live-query`: observable query transports and their failures.
- `cratis-stage-run-sandbox`: the Stage sandbox's own development users.

---
name: cratis-lens-browser-extension
description: Use when setting up Lens for a development Arc application, diagnosing app detection or checking switched identities and tenants. Not for designing access rules for Arc endpoints (use cratis-arc-authorize-request).
license: MIT
---

# Use Lens against a running Arc application

Screenplay `user` declarations are development identities Stage can offer to Lens when its development mode and explicit users switch are both on.

Lens is a Manifest V3 browser extension that impersonates a user and a tenant
against an Arc application you are developing, and executes that application's
commands and queries from a popup. Lens needs no application code changes: it
rewrites request headers and reads Arc's introspection endpoints. Running a
command from the popup sends a real request and can change application state.
Use disposable fixtures and verify the target before running a command.

Use an unpacked build in a dedicated development browser profile.

## Safety

The manifest asks for `storage`, `scripting`, `cookies`, `declarativeNetRequest`,
`declarativeNetRequestWithHostAccess` and `<all_urls>`. That combination lets the
extension present a chosen identity to any origin, read and delete cookies, and
inject into any page.

- Keep it out of a browser profile used for anything but development.
- The user roster, including claims, is stored unencrypted in
  `chrome.storage.local`.
- An application reachable outside a developer's machine while trusting the
  forwarded headers is impersonatable by anyone who can set them. Lens does not
  create that exposure — it demonstrates it.

## Install

Use the Node.js version selected by Lens’s build workflow, Yarn, and Chromium.

```bash
cd Source
yarn install
yarn build          # writes the unpacked extension to Source/dist/
```

Then open `chrome://extensions`, enable **Developer mode**, choose **Load
unpacked**, and select `Source/dist`. Chrome lists it as **Cratis Lens** — the
name in its manifest.

`yarn dev` is `vite build --watch`; the extension still has to be reloaded in
Chrome after each rebuild. `yarn ci` runs `typecheck`, `test` and `build` — the
same three the pull-request workflow runs. There is no lint script.

If you need a local ZIP rather than an unpacked build, run `yarn build-package`
from `Source`; it writes `lens-extension.zip` at the repository root.

Use Chromium for development; release packaging for other browsers does not establish runtime support.

## What the Arc application must already provide

Lens is not self-contained. It reads endpoints Arc maps for itself, and it sends
headers Arc's shipped identity handler reads only after host opt-in. There is no
Lens-specific package or middleware. For local impersonation, the development
host must set `Cratis:Arc:TrustForwardedIdentityHeaders=true` (default **false**).
Never enable this on an exposed application without a trusted ingress that
strips client-supplied identity headers.

| Route | Mapped by | Lens uses it for |
| --- | --- | --- |
| `GET /.cratis/commands` | `MapIntrospectionEndpoints`, discovery access policy | The Commands tree |
| `GET /.cratis/queries` | `MapIntrospectionEndpoints`, discovery access policy | The Queries tree |
| `GET /.cratis/users` | every `ICanProvideUsers`, identity discovery policy | The importable user roster |
| `GET /.cratis/tenants` | every `ICanProvideTenants`, identity discovery policy | The importable tenant list |
| `GET /.cratis/identity-details/schema` | the identity endpoint mapper | The schema-driven editor for a user's `identityDetails` |

`MapIntrospectionEndpoints` runs during Arc activation, subject to these settings. The user and tenant
routes return whatever the application implements — with **no implementation
registered they return an empty list**, and Lens treats a `404` on either as
"empty", not "broken". Users and tenants can also be created by hand in Lens's
Settings, so an application that provides neither still works.

All five discovery routes are anonymous by default only in
**Development**. Elsewhere they require authentication, or are not mapped when
the host cannot enforce it. `Cratis:Arc:Introspection` options `Enabled` and
`IdentityDiscovery` control mapping; `RequireAuthentication` and `Roles` control
access. Register development user/tenant providers with fixtures, not production
rosters.

## Switch context and inspect

Open the popup on the application tab. In **Context**, choose a user and tenant.
The tab reloads; check that the application reports the selected values. Use
fixture identities, whether imported from Arc or created in Lens Settings.

Open **Commands** or **Queries** to inspect discovered endpoints. Use the normal
client for commands that need a payload: Lens expects a different schema field
than Arc supplies and has no raw JSON editor. Popup queries accept path
parameters, not live subscriptions or paging options.

Read [Lens troubleshooting](references/troubleshooting.md) when context switching
fails, tabs are disabled, a payload editor is missing, or observable diagnostics
show no data.

## Verify

- `yarn ci` is clean, and Chrome loaded `Source/dist` without errors.
- The development application answers `/.cratis/commands` and `/.cratis/queries`
  anonymously under its deliberate discovery exposure policy.
- The isolated development host enables `Cratis:Arc:TrustForwardedIdentityHeaders`;
  without it, Lens's forwarded identity remains anonymous.
- Tenancy resolves from the header and the header is named
  `x-cratis-tenant-id`.
- Opening the popup on the app's tab enables the Commands tab — that is the
  detection signal.
- After switching a user, the tab reloaded and the application reports the new
  identity, not the previous one.
- Development user and tenant providers, if registered at all, return fixtures.

## Route near misses

- Designing authentication, authorization, identity details or tenancy in the
  application: `cratis-arc-authorize-request` in `cratis/application` and `cratis-arc-isolate-tenant` in `cratis/application`.
- Executing an existing command without the extension: `cratis-arc-invoke-command` in `cratis/application`.
- Observable query transports and their HTTP shapes: `cratis-arc-diagnose-live-query` in `cratis/application`.
- Inspecting a Chronicle event store: the Chronicle CLI or Workbench guidance.

# Cratis Identity: when it is the right component

## Contents

- What it is
- An application does not need it
- When it is in the picture
- Local development profile
- Anti-patterns

Read this when someone proposes Cratis Identity for an application's sign-in or user management, or when a
tool signs in "through Cratis Identity" and you must know what that means for the application.

## What it is

Cratis Identity is the OAuth authorization server for the Cratis products and the programs that call them:
the `cratis` CLI and MCP clients reaching Studio or Direct. It signs a person in, asks them to approve the
client and choose a tenant, and issues short-lived access tokens bound to one resource.

It keeps the accounts people use to sign in to the Cratis products. It is not your application's user store,
user-management screen or sign-in service.

## An application does not need it

The default for an application built on Cratis:

- People sign in through AuthProxy with the organization's own identity provider. See
  `cratis-authproxy-configure` (`references/sign-in-providers.md`).
- The application reads who the caller is, and adds its own details about that person, through Arc. See
  `cratis-arc-host-application` (`references/csharp-identity.md`) and `cratis-arc-react-bind-slice`
  (`references/typescript-identity.md`).
- What a person may do is decided in the application. See `cratis-arc-authorize-request`.

Users, roles and memberships the business cares about are application data: model them as slices like any
other behaviour.

Do not add a Cratis Identity package to an application or host your own Cratis Identity for it.

## When it is in the picture

| Situation | What to do |
| --- | --- |
| An agent or the CLI uses the Studio or Direct MCP server | The tool signs the person in through Cratis Identity. Nothing is configured in the application |
| A program must call a route of a Cratis product with a token Cratis Identity issued | That product's AuthProxy has a bearer route naming Cratis Identity as issuer. See `cratis-arc-authorize-request` (`references/authproxy.md`) for bearer routes |
| Your own programs (a CLI, an agent, another service) call your application's API | A bearer route with **your** authorization server as issuer. Same reference |

An access token Cratis Identity issued, accepted on a bearer route, says who the person is, which tenant they
chose and which scopes the client was granted. It never decides what the person may do: the receiving
application still checks that against its own roles and the tenant.

A personal access token is different. On a route that accepts them, AuthProxy only recognizes the token's
shape and forwards it: there is no authenticated person and no tenant yet. The backend must authenticate the
token itself and authorize the request, including tenant and resource access.

AuthProxy also has a `CratisIdentity` sign-in provider type. It is for a deployment that signs people in
through a Cratis Identity realm; an application with its own identity provider uses the provider types in
`cratis-authproxy-configure` instead.

## Local development profile

Cratis Identity has an opt-in local development profile, used when working on Cratis products so a local
tool can sign in to a local Studio or Direct MCP server. It runs only in the Development environment, uses a
loopback issuer with its own keys, and its tokens are accepted by no deployed service. It is never a way to
reach or stand in for a deployed environment.

## Anti-patterns

- Using Cratis Identity as the application's user database or user-management feature.
- Pointing an application's sign-in at Cratis Identity because the Cratis tools use it.
- Treating a scope in a token as permission; scopes say what the client may attempt, the application decides.
- Enabling the local development profile outside a developer machine.

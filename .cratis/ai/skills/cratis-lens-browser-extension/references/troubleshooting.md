# Troubleshoot Lens against an Arc application

## Contents

- Identity
- Tenancy
- Frontend detection
- Switch the active user or tenant
- Execute a command or query
- Query diagnostics

## Identity

Lens sends exactly three forwarded client-principal headers. Arc ignores them
and treats the request as anonymous unless
`Cratis:Arc:TrustForwardedIdentityHeaders=true`; a default Arc app therefore
does not honor Lens identity switching:

```text
X-MS-CLIENT-PRINCIPAL-ID
X-MS-CLIENT-PRINCIPAL-NAME
X-MS-CLIENT-PRINCIPAL      # base64 of the principal JSON
```

The principal document it base64-encodes is
`{ identityProvider, userId, userDetails, userRoles, claims: [{ typ, val }], … }`
with the user's `identityDetails` and `applicationProperties` spread over it.
`identityProvider` defaults to `aad` and `userRoles` falls back to
`["authenticated", "anonymous"]` when the user has no roles.

⚠️ That is Lens's **only** identity mode. There is no bearer token, no OIDC, no
sign-in. The application has to be running on the Microsoft-Identity-Platform
forwarded-header path, and the reverse proxy in front of it in production must
be the only thing that can set those headers.

## Tenancy

Lens sets one header, named by its `tenantHeaderName` setting, whose default is
`x-cratis-tenant-id`. That matches `TenancyOptions.HttpHeader`'s default, and
`TenantResolverType.Header` is Arc's default resolver — so a default Arc
application needs no change.

⚠️ **`tenantHeaderName` has no user interface.** It is a stored setting with a
default and nothing binds it to an input. An application that resolves tenancy
by query parameter, claim, subdomain, or a renamed header **cannot be driven by
Lens** without editing `chrome.storage.local` by hand. Guidance describing
a "Tenant Header Name" field on an options page is describing something that
does not exist — there is no `options_page` in the manifest at all.

## Frontend detection

Detection is not header-level and is not invisible. Lens injects a function into
the page's main world and looks for:

1. an element with `id="root"`;
2. a React fiber or container key on it (`__reactFiber…` / `__reactContainer…`);
3. a context value on the fiber tree carrying either a `reconnectQueries`
   property, or a `configuration` object with one of `baseUrl`, `apiBaseUrl`,
   `apiSurface`, `apiSurfaceBaseUrl`, `baseUri` or `baseAddress`.

The page probe recognizes `/projects/{guid}/application/{guid}` as a fallback.
If script execution errors or produces no result, the extension also accepts
`localhost` or `127.0.0.1`. A negative result from a successfully executed
probe is not overridden simply because the tab is on localhost.

If neither React inspection nor a fallback detects the application, Lens leaves it undetected — the Commands, Queries
and Query Diagnostics tabs are then **disabled**, and only Context and Settings
work. The detected base URL is also what the Commands and Queries tabs call, so
without detection there is nothing to call.

## Switch the active user or tenant

Pick both on the **Context** tab. Two things then happen, in this order:

1. The service worker rebuilds its `declarativeNetRequest` **dynamic** rules —
   at most two, one for the identity headers and one for the tenant header.
2. It deletes the Arc identity cookie `.cratis-identity` on the detected base URL
   and page origins, then reloads every open tab on those origins.

Reloading clears the frontend’s in-memory identity and requests `/.cratis/me` again. Header-based switching requires
the host-wide trust opt-in and a suitable development/ingress boundary; the
extension cannot turn unsigned headers into authenticated credentials.

The rules are scoped, deliberately. When a page origin is known the condition is
`{ urlFilter: '*', initiatorDomains: [<page host>] }`; otherwise it is
`||<base URL host>`. **With neither resolvable, no rules are installed at all** —
`host_permissions` is `<all_urls>`, so a wildcard filter would attach
impersonation headers to every XHR on every site the developer browses.

⚠️ The rules match `XMLHTTPREQUEST` **only**. Document navigations, WebSocket
connections and EventSource/SSE streams carry no injected headers. Arc's
observable-query transports (`/.cratis/queries/ws`, `/.cratis/queries/sse`) are
therefore **not** covered by header injection.

## Execute a command or query

The Commands and Queries tabs read the introspection lists and group them into a
tree by splitting the namespace on `.`.

A command is always `POST <base URL><route>` with `Content-Type: application/json`
and the active context headers, and a body built by the schema-driven editor. A
query is always `GET`, with `{name}` segments in the route substituted from the
path-parameter inputs and the same context headers.

⚠️ **The schema-driven payload form does not receive a schema from
Arc.** Lens reads an optional property named `schema` off each introspection
item, and falls back to trying `/.cratis/types/{type}`, `/.cratis/schema/{type}`,
`/.cratis/schemas/{type}` and `/.cratis/types?type={type}` in turn. Arc names the
property **`payloadSchema`** on a command and **`argumentsSchema`** on a query,
and maps none of those four fallback routes. Every branch therefore misses, and
the panel shows *"No payload schema available. Lens will execute this command
with an empty payload object."*

There is no raw JSON editor. If no schema is available, the command would send
`{}`; use the normal client for a command that needs a payload. Query inputs
come from the `{name}` segments of the route, not from a schema.

Both result panels parse defensively rather than against a contract: success is
`isSuccess` when present and HTTP 2xx otherwise, messages are harvested from
`exceptionMessages`/`errors`/`message`/`title`/`detail`, and a query payload is
unwrapped from the first of `data`, `result`, `items`, `results`, `value`,
`payload` or `content` that is present.

⚠️ **The two introspection fetches do not set context headers or opt into cross-origin credentials**, while
the Settings user/tenant refresh does send both. So an application that puts
authentication in front of `/.cratis/commands` and `/.cratis/queries` breaks
those tabs while Settings may keep working. This is the default outside
Development. Run the app in **Development**, or knowingly set
`Cratis:Arc:Introspection:RequireAuthentication=false` on an isolated development
host; do not weaken production discovery for Lens.

Queries are path-parameter GETs only: no query-string arguments, no paging or
sorting inputs, and no observable subscription from the popup.

## Query diagnostics

The Query Diagnostics tab is read-only and polls every 2 seconds. It requires the
detected Arc context to expose `observableQueryDiagnostics.getSnapshot()`; when
it does not, the panel reports no data. Nothing else in Lens depends on it.

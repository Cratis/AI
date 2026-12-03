# Services and routing

## Contents

- One service
- Several services behind one sign-in
- Limit which paths are forwarded
- What the backend receives
- The caller's Authorization header
- Machine callers
- Live connections, replicas and gRPC
- Anti-patterns

## One service

A service is an entry under `Cratis:AuthProxy:Services` with a `Backend`, a `Frontend`, or both.

```json
"Services": {
  "main": {
    "Backend": { "BaseUrl": "http://backend:8080/" },
    "Frontend": { "BaseUrl": "http://frontend:3000/" }
  }
}
```

| Request | Goes to |
|---|---|
| `/api/...` | The backend |
| Everything else | The frontend |

- A single service that declares neither `Hosts` nor `PathPrefix` receives every request. No routing header is needed.
- A service with only a `Backend` receives every path on that route, so a backend that also serves the frontend's static files is declared with `Backend` alone.
- The proxy's own endpoints (`/.cratis/login`, `/.cratis/logout`, `/.cratis/select-tenant` and the others it answers itself) are never forwarded.

## Several services behind one sign-in

With more than one service, each request has to name its service. Pick one way per service:

| Way | Declare | Use when |
|---|---|---|
| Host | `"Hosts": [ "portal.example.com" ]` | Each application has its own host. The default for separate applications. |
| Path prefix | `"PathPrefix": "/reporting"` | Several applications share a host. |
| Header or query parameter | Nothing in the proxy; the client sends `x-cratis-microservice: <service>` | Several Arc backends serve one frontend. |

- **Path prefix.** By default the service receives the path as requested and serves itself under the prefix. With `"StripPathPrefix": true` the prefix is removed and sent in `X-Forwarded-Prefix`. A `PathPrefix` cannot be `/api` or below it.
- **Header.** An Arc frontend sends `x-cratis-microservice` on HTTP requests, and as a query parameter on WebSocket and server-sent-event connections, when its `microservice` is set. See `cratis-arc-react-bind-slice` for the frontend setting. A service that has only a `Backend` and is selected this way receives `/api/...` only.
- A browser cannot put a header on a page navigation. A service whose pages a person opens directly needs a host or a path prefix.
- A sign-in on one host is not valid on another unless `Session:CookieDomain` is set. See [sessions-and-logout.md](sessions-and-logout.md).

## Limit which paths are forwarded

Both lists belong to a service. Each entry is `{ "Path": "...", "Match": "Prefix" | "Exact", "Methods": [ ... ] }`; `Match` defaults to `Prefix` and an empty `Methods` matches every method.

| Setting | Effect | Use when |
|---|---|---|
| `DeniedPaths` | A matching path is never forwarded, also for a signed-in caller. It answers `404`. | The application has internal endpoints that must not be reachable from outside: diagnostics, an OpenAPI document. |
| `ForwardedPaths` | When the list has entries, only matching paths are forwarded. | Only a small surface of the service is exposed. |

- A matching deny rule always wins.
- Paths here are relative to the service, after `StripPathPrefix` has removed the prefix. `AnonymousPaths` entries are the public path, before stripping.
- `/` is valid only with `"Match": "Exact"`.
- `AnonymousPaths` opens paths to callers without a session. That decision, and bearer routes, are covered in `cratis-arc-authorize-request` (`references/authproxy.md`).

## What the backend receives

| Header | Content |
|---|---|
| `x-ms-client-principal`, `x-ms-client-principal-id`, `x-ms-client-principal-name` | The authenticated caller. Arc reads these once it trusts forwarded identity. |
| `x-cratis-tenant-id` | The tenant the proxy resolved. |
| `x-cratis-microservice` | The service that routing selected as the destination. Not the value the caller sent. |

- The proxy removes every copy of these headers that the caller sent.
- `Tenant-ID` and `Service-ID` carry the same values and are deprecated. Read the `x-cratis-` names.
- On a bearer route the backend also receives `x-cratis-token-scope` (the granted scopes, space-separated) and `x-cratis-token-client-id` (the client the token was issued to). The client id is what the client asserts; a public client cannot prove which program uses it.
- On an anonymous path the proxy forwards no identity at all, also for a signed-in caller.

## The caller's Authorization header

A request authenticated by the proxy session has the `Authorization` header the caller sent removed. A request with both a bearer token and the session cookie is refused: `401` on an ordinary protected path, `400` on a bearer route. A client sends one or the other.

| The backend needs | Set on the service |
|---|---|
| Only to know who the caller is | Nothing. The identity headers are enough. The default. |
| To call a downstream API as the signed-in person (Microsoft Graph, another API through the on-behalf-of flow) | `"AccessToken": { "Scopes": [ "api://reporting/access_as_user" ] }` |
| A non-bearer `Authorization` header the caller sent, unchanged | `"CallerAuthorizationHeader": "Forward"`. It never lets a bearer token through beside the session cookie. |

With `AccessToken` the proxy obtains a token for the backend's audience and forwards it as `Authorization: Bearer <token>`. It requires `Scopes` or `Resource`, a `Backend` on the service, and an OIDC provider that issues refresh tokens (request `offline_access`).

## Machine callers

| Situation | Use |
|---|---|
| An authorization server already issues tokens for the callers | A bearer route on the service. The default. See `cratis-arc-authorize-request` (`references/authproxy.md`). |
| The application owns its client ids and secrets and there is no authorization server | `ClientCredentials` on the service. |

With `ClientCredentials` the proxy exposes `POST /.cratis/token` (`grant_type=client_credentials`, `client_id`, `client_secret`, and `service` when more than one service has client credentials). It sends the credentials to the service's `VerificationPath`; a `2xx` answer issues a bearer token valid on the service's `RoutePrefix` (default `/api`), together with a refresh token. The application stores and verifies the secrets; the proxy only issues and validates the tokens.

## Live connections, replicas and gRPC

- **Idle limit.** `ActivityTimeout` is how long a request, WebSocket or server-sent-event stream may stay silent before the proxy cuts it. The default is five minutes. Set it at the root (`Cratis:AuthProxy:ActivityTimeout`), on a service, or on its `Backend` or `Frontend`; the most specific value wins.
- **Observable queries.** A live query that stays quiet longer than the limit is cut and the client reconnects. Raise the limit on that service when the reconnects are a problem, and raise the idle limit of whatever sits in front of the proxy as well: the shortest limit on the path wins.
- **A stream is authorized when it opens.** A person whose access is removed keeps an open stream until it closes.
- **Sticky routing.** `StickyRouting` on a `Backend` pins each browser to one replica. Use it only when the backend keeps per-replica caches. It is a cache hint, not a security boundary.
- **gRPC.** A gRPC backend needs `"Protocol": "Http2"` on its `Backend`. Behind an ingress that terminates TLS the proxy also needs its `GrpcListener`.

## Anti-patterns

- Routing page navigations by `x-cratis-microservice`. A navigation carries no custom header; use `Hosts` or `PathPrefix`.
- Reading `Tenant-ID` or `Service-ID` in new backend code.
- Forwarding a token from the browser so the backend can call a downstream API. Use `AccessToken`.
- Hiding an internal endpoint by leaving it out of the frontend. Declare it in `DeniedPaths`.
- Sending a bearer token and the session cookie on the same request.
- Treating `x-cratis-token-client-id` as proof of which program is calling.

# Configuring the rendered .NET host

## Contents

- Settings and secrets
- Application-wide sign-in
- Identity from an authenticating proxy
- Runtime files for modeled sign-in and onboarding
- Named sinks
- Modeled features that need deployment settings
- Values the host provides
- Event source ids in traces
- Diagnostics in model bodies

The `Couriers`, `Region` and `Tracing` keys and the host names are illustrative.

## Settings and secrets

`appsettings.json` is scaffold: it holds the generated API route settings and development defaults
for Chronicle (`Cratis:Chronicle:EventStore`, `Cratis:Chronicle:ConnectionString`) and MongoDB
(`Cratis:MongoDB:Server`, `Cratis:MongoDB:Database`). An application-scope render can overwrite it.
Supply your own settings, and overrides of these, through environment variables or deployment
configuration. A `:` in a key becomes `__`; a list entry adds its index as another segment:

```sh
export Couriers__BaseAddress=https://couriers.example.com/v1/
export Cratis__Chronicle__ConnectionString=chronicle://<client>:<secret>@chronicle.example.com:35000
```

- End a base address with `/` so relative requests keep its path.
- Bind options with `ValidateOnStart()` in the services hook so a missing setting stops start-up
  instead of failing the first request.
- Keep secrets in a secret store or the environment, never in `appsettings.json` or `Customizations/`.

## Application-wide sign-in

The host contains Microsoft Entra ID sign-in, off until configured. It turns on when
`Cratis:Authentication:EntraId` or `Cratis:Authentication:PublicOrigin` exists; supply both through
the environment or a secret store.

| Key | Required | Sets |
| --- | --- | --- |
| `Cratis:Authentication:PublicOrigin` | Yes | The exact origin browsers use: scheme, host, optional port. Every redirect URI and the `Origin` check use it |
| `Cratis:Authentication:EntraId:TenantId` | Yes | The tenant users sign in against |
| `Cratis:Authentication:EntraId:ClientId` | Yes | The app registration's client id |
| `Cratis:Authentication:EntraId:ClientCredentials` | Yes | One or more credentials; prefer a certificate or federated managed identity over a client secret |
| `Cratis:Authentication:EntraId:Instance`, `Audience` | No | Bound by Microsoft.Identity.Web |
| `Cratis:Authentication:EntraId:CallbackPath`, `SignedOutCallbackPath` | No | Appended to `PublicOrigin` for the sign-in and post-logout redirect URIs |

- Register `PublicOrigin` plus each callback path as redirect URIs in the app registration; they must
  match exactly, scheme and port included.
- A partial or invalid configuration stops start-up with `InvalidAuthenticationConfiguration`, which
  names the key. `PublicOrigin` must be `https`, or `http` on a loopback host, with no path, query,
  fragment or user information.
- When on, every route needs sign-in, your endpoints included, except `GET` and `HEAD` on
  `/healthz`. Browsers get a cookie session; a request with an `Authorization` header uses bearer
  authentication only. Cookie requests that change state and WebSocket upgrades need an `Origin`
  equal to `PublicOrigin`.
- Sign-in decides who is signed in; it adds no authorization policies and does not choose a persona.
- Locally, set `PublicOrigin` to the origin the browser uses (the Vite dev server's while developing
  the frontend) and add the callback paths to the `proxy` block of `.frontend/vite.config.ts` (a
  scaffold edit). Cookies are always `Secure`.
- With several instances, configure ASP.NET Core data protection key sharing in the services hook.
  The token cache is in memory per instance.

## Identity from an authenticating proxy

Rendering a supported modeled provider (`EntraId`, `GitHub`, `Google`, `Apple` or `OpenId`)
enables forwarded identity trust automatically for AuthProxy. Otherwise Arc ignores the forwarded
`x-ms-client-principal*` headers unless you opt in. When those headers are the only identity,
ignoring them leaves the request anonymous.

Whenever trust is enabled, automatically or manually, the backend must **not be directly
reachable**. Every request must go through a trusted proxy that strips caller-supplied identity
headers and sets its own. Opt in manually only after enforcing that boundary, for example with
App Service authentication. Either set `Cratis__Arc__TrustForwardedIdentityHeaders=true`, or add
this to `ConfigureServices` with `using Cratis.Arc;`:

```csharp
builder.Services.Configure<ArcOptions>(options => options.TrustForwardedIdentityHeaders = true);
```

`cratis render` has no option to render signature verification of forwarded identity. To require
signed forwarding, configure Arc's `Cratis:Arc:ForwardedIdentity` settings (`Enabled`, `Audience`,
`Keys`) yourself through the environment; `cratis-arc-host-application` covers them.

Outside the Development environment, Arc's discovery endpoints (`/.cratis/commands`,
`/.cratis/queries`, `/.cratis/users`, `/.cratis/tenants`, `/.cratis/identity-details/schema`) also
require an authenticated caller. The generated frontend does not use them.

## Runtime files for modeled sign-in and onboarding

A model with `authentication` renders these beside the application. They are generated; never edit
them. Whatever runs the application (`cratis run`, or your deployment) reads them and supplies the
values.

| File | Holds |
| --- | --- |
| `.runtime/authproxy.application.json` | The modeled providers in AuthProxy's `Cratis:AuthProxy:Application` shape, and `Onboarding: true` when the model declares onboarding |
| `.runtime/environment.json` | Every environment key the model needs: `key`, `secret`, and, where known, `target` (`application` or `authProxy`) and the `configuration` path the value must be supplied as |
| `.runtime/ante.onboarding.json` | Ante's `Ante:Onboarding` settings, only with modeled onboarding |

- Give AuthProxy each provider value as
  `Cratis:AuthProxy:Application:Environment:authentication.providers.<Identity>.<key>`. `<Identity>` is
  spelled exactly as in the model, and the dotted last segment is one key: as an environment variable
  only `:` becomes `__`. The keys are `clientId` and `clientSecret` for every provider, plus `tenantId`
  for `EntraId` and `authority` for `OpenId`.
- The rendered host reads `CRATIS_CHRONICLE_CONNECTION_STRING_FILE` when it names an existing file:
  the file's content replaces `Cratis:Chronicle:ConnectionString`, so the secret need not be in the
  environment.
- The plan warns `STAGE-AUTH-003` while forwarded identity is unsigned: the application then trusts
  whatever reaches it, so only AuthProxy may reach it. `STAGE-AUTH-001` reports a provider kind
  AuthProxy does not know; that provider is left out.
- With `SignedForwardedIdentity` on in the plan options, `appsettings.json` gets
  `Cratis:Arc:ForwardedIdentity` with `Enabled`, the audience `<application>-api` and one key id
  `<application>-v1` (the application name lower-cased, other characters collapsed to `-`), and
  `STAGE-AUTH-003` is gone. The renderer writes no secret. Supply the same value, the base64 of 32
  random bytes, to both sides: the application as `Cratis:Arc:ForwardedIdentity:Keys:0:SecretBase64`,
  and AuthProxy as `Cratis:AuthProxy:Services:<name>:ForwardedIdentity:SecretBase64` together with
  that audience and key id, where `<name>` is the AuthProxy service routing to the application.
- Modeled onboarding also needs `Cratis:Application:PublicBaseUrl` (AuthProxy's public origin, used
  in invitation links) and the keys `onboarding.email.sender` and `onboarding.email.server.host`,
  `.port`, `.username` and `.password`. The application reads each key from the file of that name in
  the folder `CRATIS_SECRETS_DIRECTORY` names, otherwise from configuration as
  `Cratis:Environment:<key>`; `CRATIS_ENVIRONMENT` names the environment (`development` when unset).
  A non-empty `CRATIS_MAIL_PICKUP_FOLDER` makes it write `.eml` files there instead of sending.

## Named sinks

A read model or graph that names a `sink` in the model renders with `[Sink("<Name>")]`, and the
development files map every declared sink so the application runs as rendered:

| Sink kind | Rendered development mapping |
| --- | --- |
| `readmodels` | `docker-compose.yml` sets `Cratis__Chronicle__Sinks__Configurations__<Name>__Type=MongoDB` and `__ConnectionDetails` on the `chronicle` service; `appsettings.json` sets `Cratis:MongoDB:Sinks:<Name>:Server` |
| `graphs` | `docker-compose.yml` sets `__Type=Neo4j`, `__Server`, `__UserName`, `__PasswordSecret` (the `NEO4J_PASSWORD` variable) and `__DatabaseMode=Single`; nothing in `appsettings.json` |

In a deployment, map each sink name in two places, or the kernel refuses the registration or the
query reads the wrong server:

- the kernel: `Cratis__Chronicle__Sinks__Configurations__<Name>__*`;
- the application, for `readmodels` sinks only: `Cratis__MongoDB__Sinks__<Name>__Server`, or
  `__ServerFile` naming a file that holds the connection string. Set one of the two, never both.

In deployment configuration, sink names are matched ignoring case. In the model, a read model selects a sink only by its exact declared name. The application reads a named sink from the database name of
its default MongoDB connection, on the sink's server. A query over a graph is refused
(`STAGE-ESM-068`), whatever sink the graph names.

## Modeled features that need deployment settings

| Modeled feature | What the rendered application needs |
| --- | --- |
| Availability audiences | Grants and suspensions come from Showrunner GuestList; the development switch and the results a closed gate returns are in `cratis-screenplay-availability` |
| State machines and workflows | The host runs its own Orleans silo with in-memory grain storage. Workflow history is journaled in Chronicle and survives a restart; the index of active runs does not, so do not treat the default as a recovery configuration |

## Values the host provides

A model value declared `from host`, such as `provide region String from host`, is read from the
`IHostContextValues` service (`Cratis.Arc.Availability.Context.Providers`). When the model provides
values, the rendered host registers an empty `InMemoryHostContextValues`; replace it in
`ConfigureServices`:

```csharp
var hostValues = new InMemoryHostContextValues();
hostValues.Set("region", builder.Configuration["Region"] ?? "unassigned");
builder.Services.AddSingleton<IHostContextValues>(hostValues);
```

- Set each value under the name the model declares.
- Reading a required value (declared without `?`) that the host does not supply throws
  `RequiredContextValueAbsentException`.
- For a value that depends on the request, implement `IHostContextValues` yourself: `Get(name,
  cancellationToken)` returns `ContextValueOutcome.Present(value)` or `ContextValueOutcome.Absent`
  (`Cratis.Arc.Availability.Context`). Register it scoped; values resolve lazily, once per request.

## Event source ids in traces

A rendered application leaves event source ids out of Chronicle trace spans, because ids can
identify people. No `Customizations/` seam is documented for this. To opt in, change the
`WithTelemetry` callback in the scaffold `Program.cs` and protect that edit, since an
application-scope render refuses it unless approved with `--force`, which overwrites it:

```csharp
.WithTelemetry(telemetry =>
{
    telemetry.EventSourceIdTracing = EventSourceIdTracing.Hashed;
    telemetry.EventSourceIdHashKey = builder.Configuration["Tracing:EventSourceIdHashKey"];
}));
```

`EventSourceIdTracing` (`Cratis.Chronicle.Diagnostics`) is `Omitted` (the rendered default),
`Hashed` (a keyed pseudonym; needs an `EventSourceIdHashKey` of at least 32 characters from a secret
store, or start-up validation fails) or `Raw` (the id as is; only when your tracing backend may
hold it). Stored event source ids are unaffected.

## Diagnostics in model bodies

`cratis render` wraps supported inline `.play` bodies in `#line` directives when the physical model
root and the destination are known and every source document exists there. Compiler errors and
debugger locations for those bodies then point at the `.play` file and line; fix them in the model,
not the generated file. The paths are relative to each generated file, so keep the model and output
folders in the same relative layout when building elsewhere, such as in CI.

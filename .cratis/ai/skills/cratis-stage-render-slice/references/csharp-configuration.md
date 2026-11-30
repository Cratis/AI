# Configuring the rendered .NET host

## Contents

- Settings and secrets
- Application-wide sign-in
- Identity from an authenticating proxy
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

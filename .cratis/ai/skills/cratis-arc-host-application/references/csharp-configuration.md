# Configure a C# Arc host

## Contents

- Where settings come from
- Core, commands and queries
- Routes
- Identity and discovery
- Tenancy
- Read protection
- Well-known endpoints
- Start with the symptom

## Where settings come from

| Section | Read by | Holds |
| --- | --- | --- |
| `Cratis:Arc` | `AddCratisArc`, `AddCratis` | `ArcOptions`: everything on this page. |
| `Cratis:Chronicle` | `AddCratis`, `WithChronicle()` | Chronicle client options. Arc only makes the tenant select the event-store namespace. |
| `Cratis:MongoDB` | `WithMongoDB()` | `Server` and `Database` (both required), plus the options in `cratis-arc-connect-storage`. |
| `Cratis:EntityFrameworkCore` | `WithEntityFrameworkCore()` | `ConnectionString`, `AutoDiscoverDbContexts`, `ConnectionResolution`. |

Environment variables replace `:` with `__` (`Cratis__Arc__Tenancy__HttpHeader`); list items take an index (`Cratis__Arc__Query__AllowedWebSocketOrigins__0`). Keys are case-insensitive. The options callback (`configureOptions`, or `configureArcOptions` with `AddCratis`) runs after binding and wins for what it sets. Keep secrets out of committed settings.

Keys below are relative to `Cratis:Arc`.

## Core, commands and queries

| Key | Default | Change it when |
| --- | --- | --- |
| `ExposeExceptionDetails` | `true` only in Development | Never in production. Development is the host environment, or `ASPNETCORE_ENVIRONMENT` then `DOTNET_ENVIRONMENT` without a host. |
| `CorrelationId:HttpHeader` | `X-Correlation-ID` | The gateway uses another correlation header. |
| `Calendar:TimeZone` | `UTC` | Business dates follow a zone; use an IANA id such as `Europe/Oslo`. An unknown id stops the host. |
| `Hosting:ApplicationUrl` | `http://+:5001/` | Self-hosted listener only. Use a loopback URL locally. |
| `Command:MaximumCallerAllowedSeverity` | `Warning` | Callers may allow a different validation severity through. |
| `Command:IgnoreCallerAllowedSeverity` | `false` | The caller's severity header must be ignored. |
| `Query:KeepAliveInterval` | `00:00:30` | A proxy closes idle observable-query connections sooner. Zero or negative disables it. |
| `Query:MaxQueuedEmissionsPerSubscription` | `256` | A slow client should be disconnected earlier or later; it gets a fresh result on reconnect. |
| `Query:AllowedWebSocketOrigins` | not set (any origin) | Set allowed frontend origins in production. Empty permits same-origin only; `*` permits any origin. Non-browser requests without Origin still pass this check: it is not authentication. |
| `QueryHealth:RequireAuthentication` | unset: anonymous in Development, authenticated elsewhere | The query-health feed needs sign-in in Development too. |
| `QueryHealth:Roles` | not set | Only some roles may read the feed. |

In the options callback use `JsonSerializerOptions` (customize the serializer), `AddJsonTypeInfoResolver(resolver)` (source-generated JSON metadata ahead of Arc's), `Artifacts.Include(assembly)` (opt an assembly's commands and queries in), `IdentityDetailsProvider` (select one provider type when several are discovered) and `ConnectionResolution` (see `cratis-arc-connect-storage`).

For example, these settings behind an HTTPS gateway keep a live-query backlog small and protect operator diagnostics:

```json
{"Cratis":{"Arc":{
  "ExposeExceptionDetails":false,
  "CorrelationId":{"HttpHeader":"X-Request-ID"},
  "Calendar":{"TimeZone":"Europe/Oslo"},
  "Query":{"AllowedWebSocketOrigins":["https://dispatch.example"],"KeepAliveInterval":"00:00:15","MaxQueuedEmissionsPerSubscription":32},
  "QueryHealth":{"Roles":"Operator"},
  "Introspection":{"RequireAuthentication":true,"IdentityDiscovery":false},
  "Command":{"IgnoreCallerAllowedSeverity":true},
  "ReadProtection":{"MaximumMode":"Measure","MeasureSampleRate":"0.25"}
}}}
```

For a cross-assembly query, call `options.Artifacts.Include(typeof(DepotStatus).Assembly)` and inspect `IncludedAssemblies` for explicit inclusions. To bound HTTP request bodies on ASP.NET Core use `builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1_048_576)`; verify oversized requests are rejected at the intended boundary.

## Routes

Keys are under `GeneratedApis`. The MSBuild properties configure proxy generation and must describe the same routes; they do not configure the running host.

| Key | Default | Matching build property |
| --- | --- | --- |
| `RoutePrefix` | `api` | `CratisProxiesApiPrefix` |
| `SegmentsToSkipForRoute` | `0` | `CratisProxiesSegmentsToSkip` |
| `IncludeCommandNameInRoute` | `true` | Inverse of `CratisProxiesSkipCommandNameInRoute` |
| `IncludeQueryNameInRoute` | `true` | Inverse of `CratisProxiesSkipQueryNameInRoute` |
| `EnableQueryHttpMethod` | `true` | None. Set `false` when infrastructure rejects the HTTP `QUERY` method. |

`EndpointGroups:Ports`, `EndpointGroups:RoutePrefixes` and `EndpointGroups:ServeDefaultGroupOnGroupPorts` (`false`) place groups of endpoints on their own ports or prefixes.

## Identity and discovery

| Key | Default | Change it when |
| --- | --- | --- |
| `TrustForwardedIdentityHeaders` | `false` | A trusted ingress authenticates callers and replaces the identity headers. Required before the header scheme authenticates anyone. |
| `Introspection:Enabled` | `true` | A deployed host needs no command, query and structure catalogs. |
| `Introspection:IdentityDiscovery` | `true` | A deployed host needs no user list, tenant list or identity-details schema. |
| `Introspection:RequireAuthentication` | unset: anonymous in Development, authenticated elsewhere | Rarely. When authentication is required by default but the host cannot enforce it, the discovery endpoints stay unmapped with a warning. |
| `Introspection:Roles` | not set | Only some roles may read discovery; this requires sign-in in every environment. |
| `ForwardedIdentity:Enabled`, `:Audience`, `:Keys` (`KeyId`, `SecretBase64`), `:ClientCertificate:*` | off | The ingress signs the identity it forwards. Once on, unsigned forwards establish no identity. |
| `OnBehalfOf:Enabled`, `:Issuer`, `:Audience`, `:Service`, `:SigningKeys` (`KeyId`, `PublicKeyPem`), `:ClockSkew` (`00:00:30`) | off | Support staff or agents act on behalf of a user and both identities must be kept. |

`Introspection:TrustForwardedIdentityHeaders` also enables header trust; leave both switches off unless the ingress boundary is enforced. Both forwarding modes also need `TrustForwardedIdentityHeaders`. Set `Roles` to a comma-separated list; any listed role suffices.

## Tenancy

| Key | Default |
| --- | --- |
| `Tenancy:ResolverType` | `Header` (`Query`, `Claim`, `Subdomain`, `Fixed`, `Development`) |
| `Tenancy:HttpHeader` | `x-cratis-tenant-id` |
| `Tenancy:QueryParameter` | `tenantId` |
| `Tenancy:ClaimType` | `tenant_id` |
| `Tenancy:BaseDomain` | empty; required for `Subdomain` |
| `Tenancy:FixedTenantId` | `development` |
| `Tenancy:IngressValidatesTenant`, `Tenancy:StrictValidatorMembership`, `Tenancy:RequireDuplicateHeaderPreservation` | `false` |

`DevelopmentTenantId` aliases `FixedTenantId`; set only `FixedTenantId`. The `cratis-arc-isolate-tenant` skill explains each and when to set it.

## Read protection

Runtime policy lives under `Cratis:Arc:ReadProtection`; for each key it wins over the root `ReadProtection` section. Set it through configuration, not the options callback. `MaximumMode` defaults to `On` (no cap) and can only lower the mode declared at build time with `CratisReadProtection`. `RequireGeneratedMetadata` defaults to `true`. `StartupAdmissionCheck` defaults to `Default`. In Measure mode, `MeasureSampleRate` defaults to `0.1`, `MeasureTailTimeout` to `250` ms, `MeasureScanTimeout` to `5000` ms and `MeasureScanLimit` to `500` events.

## Well-known endpoints

| Endpoint | Serves |
| --- | --- |
| `/.cratis/me` | The signed-in caller's identity and details. 401 without a principal, 403 when the details provider refuses entry. |
| `/.cratis/commands`, `/.cratis/queries`, `/.cratis/structure` | Discovery catalogs (`Introspection:Enabled`). |
| `/.cratis/users`, `/.cratis/tenants`, `/.cratis/identity-details/schema` | Development rosters and the details schema (`Introspection:IdentityDiscovery`). |
| `/.cratis/queries/health` | Query-health feed (`QueryHealth:*`). |
| `/.cratis/queries/ws`, `/.cratis/queries/sse` (+ `/subscribe`, `/unsubscribe`) | Shared observable-query transports used by the frontend. |
| `/.cratis/event-model/` | Event-model viewer, when mapped. |

A catalog lists every included operation to whoever may read it; discovery access is separate from permission to execute.

## Start with the symptom

- **Build succeeds but no proxies appear:** check `CratisProxiesOutputPath` (empty means generation is off) and `CratisProxiesSkip`.
- **Generated requests return 404:** compare the generated route with the running endpoint and the four matching settings above; then check discovery with `/.cratis/queries` or `/.cratis/commands`.
- **Requests go to the wrong path behind a gateway:** in React, use `apiBasePath` for the deployment prefix, not the `/api` already in the proxy route. Match the path the ingress sends to the host. When the ingress keeps the prefix, call `app.UsePathBase("/workbench")` before `app.UseCratisArc()` (the self-hosted `ArcApplication` has the same `UsePathBase`), and give the frontend router the same base. When the ingress strips the prefix, the host needs no path base; the frontend still does.
- **Everyone is anonymous with `AddCratis()`:** the header scheme ignores forwarded identity until `TrustForwardedIdentityHeaders` is on; startup logs a warning naming the setting.
- **Discovery returns 404 or challenges:** check which introspection switches are on and what authentication and roles they require. Outside Development the host needs an authentication mechanism or the endpoints are not mapped.
- **The query-health feed refuses access:** check `QueryHealth:RequireAuthentication` and `QueryHealth:Roles`, not the discovery settings.
- **Observable queries disconnect while idle:** compare `Query:KeepAliveInterval` with the proxy's idle timeout.
- **Startup rejects the time zone:** use an IANA id for `Calendar:TimeZone`.
- **Startup fails naming MongoDB `Server` or `Database`:** both are required once `WithMongoDB()` is called; check that the values reach the host.
- **Self-hosted host fails resolving `IActionDescriptorCollectionProvider`:** the project references `Cratis.Arc`; use `Cratis.Arc.Core` alone.
- **A setting has no effect:** check the key and its provider, then look for an options callback overriding it. For read protection, check the namespaced runtime key and the compiled mode separately.

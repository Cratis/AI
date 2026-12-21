# Security review in Java

## Event log and personal data

The JVM Arc Chronicle integration adds a `Command` causation entry containing the command's simple and full type names and its command key, when present. It preserves inherited Chronicle causation where supplied; it does not inspect arbitrary command fields. Do not put secrets in keys or use an input-field exclusion as a substitute. Inspect custom and inherited causation and the event payload independently.

## Authorization and tenant isolation

- Use `@Authorize`, `@Roles` or intentionally `@AllowAnonymous`. Match policy names to Spring beans implementing `AuthorizationPolicy`; Java code can use `BlockingAuthorizationPolicyAdapter` or `AsyncAuthorizationPolicyAdapter`. Named policies receive the principal, so use authorization filter beans for checks against tenant-keyed authoritative records. See `cratis-arc-authorize-request` for declarations, filters and live delivery.
- Set and test `cratis.arc.tenancy.required` independently of membership. The default claim constraint rejects nonmatching nonblank membership claims from authenticated callers but admits missing claims; fixed/development sources are not constrained by it. Supply a `TenantAccessEvaluator` bean when missing membership must deny. Confirm that the tenant used by storage is the tenant the gate checked; see `cratis-arc-isolate-tenant`.

## Identity and exposure

- Enable `cratis.arc.platform-identity.enabled` only behind an authenticating, isolated ingress that strips and replaces identity headers. Configure an `ArcPlatformIdentityTrust` bean for that ingress; the default does not trust it.
- In each application-owned `SecurityFilterChain` that accepts the bridge, use `http.addFilterBefore(filter, AnonymousAuthenticationFilter.class)` with the injected `ArcPlatformAuthenticationFilter`, ordering it after existing authentication mechanisms. Do not register this as a servlet filter: keep `arcPlatformAuthenticationFilterRegistration` disabled. Chains without the filter ignore the platform headers. The enabled bridge's fallback chain requires authentication on every route and keeps CSRF; Arc anonymous endpoint metadata cannot open that chain.
- Verify invalid submissions are rejected rather than promoted to an identity and valid ones do not replace an already authenticated Spring principal. Keep request-attribute security context support for redispatch; the bridge does not persist authentication in the session. Review discovery and origin admission in `cratis-arc-host-application`.

## Not supported in this SDK

- Arc verified-caller capability installers: use host credential verification or route to the capability-owning service. The platform bridge accepts only ingress-attested identity; review signed v2 via `cratis.arc.forwarded-identity.v2` and its `ForwardedIdentityNonceStore` bean.

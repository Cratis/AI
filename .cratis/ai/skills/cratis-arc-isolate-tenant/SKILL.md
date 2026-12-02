---
name: cratis-arc-isolate-tenant
description: Use when resolving a request tenant, checking tenant membership or isolating a background job's storage scope in any Arc SDK; this is the cross-SDK isolation checklist. For Node server tenancy setup use cratis-arc-tenancy-typescript; for JVM identity and tenant setup use cratis-arc-identity-and-tenancy-kotlin. Not for connecting a read-model database (use cratis-arc-connect-storage).
---

# Isolate an operation by tenant

Tenant selection answers **which tenant?** Membership answers **may this caller use it?** Storage isolation answers **where does this operation read and write?** Passing any one of these checks proves neither of the others. Within a shared tenant, ordinary resource authorization still applies.

This skill is the isolation checklist for every SDK. Where an SDK has a specialist skill, that skill owns the setup detail: `cratis-arc-tenancy-typescript` for Node servers; `cratis-arc-identity-and-tenancy-kotlin` (identity and tenant resolution) and `cratis-arc-spring-data-kotlin` (tenant-routed stores) for JVM hosts. Without one, your language reference covers the setup. Rules inside one tenant (roles, ownership, policies) belong to `cratis-arc-authorize-request`.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

## Default path: an authenticated request for a named tenant

1. Authenticate the caller, then pick the selector by **who chooses the active tenant**. If the caller switches among their memberships per request, use the header selector (`x-cratis-tenant-id`). If the identity provider assigns one active tenant, use its verified claim (normally `tenant_id`), kept separate from any list of grants. Treat either result as a request, never as a grant.
2. Before tenant-dependent work, require a named selection and positive membership evidence from the verified principal or an authoritative membership policy. Test missing, default and nonmember selections: none may invoke the handler or access business data.
3. Resolve tenant-bound services **after** admission. Use the established operation context, not a second read of the header or claim. Verify both the write target and the read target; configuring a resolver alone does not partition a database.
4. Names are illustrative: write dispatch ticket 42 with a different destination in each of two tenants, then read 42 as a member of each. Each read must return only that tenant's destination. Stop if either the denial test or the isolation test fails.

## Capability catalog

- **Header name:** change it only to match an existing ingress or client contract; handle ambiguous header values before accepting a tenant.
- **Query parameter:** select by a named query parameter (normally `tenantId`) when the client contract uses a URL selector; authorize it like a header.
- **Claim type:** select from a verified principal claim (normally `tenant_id`) when the identity provider assigns the active tenant.
- **Subdomain and base domain:** select the single label immediately before the configured base domain when tenants have dedicated hosts. Protect the fallback header too: a nonmatching host can select through it. This Arc resolver is separate from Cratis AuthProxy's own tenant resolution: AuthProxy refuses to start when its own tenant resolutions include the `SubHost` strategy and its session cookie domain is set. Read the AuthProxy reference in `cratis-arc-authorize-request` before sharing a sign-in across hosts.
- **Fixed ID:** select one configured tenant for a single-tenant deployment, independently of the caller; this is not membership evidence.
- **Development selector:** use a stable local tenant for development without requiring a caller selection.
- **Custom resolver:** supply trusted selection logic for an application-specific source; validate its result before use.
- **Ordered sources:** where supported, use the first matching source only when multiple client contracts must coexist; a weaker fallback must not bypass admission.
- **Configuration validation:** validate selector names and base-domain settings at startup according to the host's rules; do not rely on an invalid domain silently selecting nothing.
- **Required selection:** refuse absence for tenant-only work; do not confuse a default or unset sentinel with a named tenant.
- **Membership claim:** compare the selected tenant to authenticated grants when the identity provider lists memberships. A claim constraint that allows missing claims is not a positive membership check.
- **Membership policy:** install a deny-by-default evaluator or pre-execution filter when grants require application policy; check both commands and queries.
- **Ingress verification declaration:** suppress the C# startup warning only when ingress actually verifies tenants; this declaration adds no runtime check.
- **Duplicate-header preservation:** require a capable C# host when duplicate selector headers must remain distinguishable.
- **Strict validator membership:** enable the C# option to treat membership denials from validators as authorization failures, not suppressible validation errors.
- **Tenant identity and current context:** distinguish default from named IDs and read the resolved tenant within the operation rather than passing a caller-supplied ID to storage.
- **Explicit scope:** for a trusted background job, authorize its tenant first, establish a fresh tenant context, resolve services inside it and release it before processing the next job.
- **Tenant providers:** publish tenant IDs and display names when local development tools need a chooser; a directory entry does not grant access.
- **Storage selection:** bind tenant-aware reads and writes to the same partition, database or Chronicle namespace; check overrides that could route multiple tenants to one target. For connection setup use `cratis-arc-connect-storage`.

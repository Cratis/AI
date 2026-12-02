# Security review in Go

## Event log and personal data

The Arc Chronicle integration records the command's name, full identity and event sequence in causation. It does not reflect command fields. The optional `Audit func(commands.CommandContext) map[string]string` contributes application-selected values. Empty or reserved keys are skipped; each value is cut after 1,024 runes and marked with an ellipsis if truncated. An 8,192-byte key/value budget includes the built-in fields; additional entries are considered in sorted key order and skipped if they do not fit. Supply only explicitly allowed, non-sensitive values: the callback is responsible for exclusions. Check the resulting append, not just the callback's return value.

## Authorization and tenant isolation

- Declare command or query access with `WithAuthorization`; use `queries.WithModelAuthorization` for a read model. An undeclared operation is open unless `Options.Authorization.Fallback` supplies a baseline or the host independently protects it. An empty `metadata.Authorization` as fallback requires sign-in.
- Register named policies using `b.Policies().Register` before `Build`. A shared policy must be concurrency-safe; use `authorization.RegisterPolicy` for operation-scoped dependencies. Startup must succeed with all declared policies resolved. `PolicyOptions.EvaluatesAnonymous` is for policy-only guest paths; test them separately from endpoints requiring roles and host authentication.
- Use `Options.Membership` with `tenancy.Membership` or `tenancy.MembershipFunc`; the callback receives the principal and selected tenant. Deny unknown membership, including on otherwise public operations, and cover selected-but-unauthorized and missing tenants. `Options.RequireTenant` rejects an unset tenant, not the named default. Recheck loss of membership on live delivery; use `AddEmissionGuard` for additional subscription-specific checks.
- See Register a policy and Shared gates and observable delivery in `cratis-arc-authorize-request`, and `cratis-arc-isolate-tenant` for isolation strategy and storage mapping.

## Identity and exposure

- Only enable `authentication.MicrosoftIdentityPlatform` with `MicrosoftIdentityOptions.TrustForwardedIdentityHeaders` behind an isolating, authenticating ingress. Treat forwarding as trust in that ingress, not as token verification.
- Review the effective `Introspection`, `QueryHealth`, `Observable` and `ExposeExceptionDetails` options. See `cratis-arc-host-application` for their configuration and `cratis-arc-diagnose-live-query` for stream checks.

## Not supported in this SDK

- Per-operation authentication schemes: establish accepted credentials in the host authentication chain instead.
- Arc verified-caller capability installers: verify credentials and receiving-resource bindings at the host boundary and enforce product authorization independently.

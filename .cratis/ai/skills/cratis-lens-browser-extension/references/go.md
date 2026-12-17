# Prepare an Arc Go host for Lens

- **Discovery**: run with a `Development` environment for anonymous discovery and leave `Introspection.Enabled` on. `Introspection.RequireAuthentication` can explicitly override the environment default; access roles also require authentication. Outside Development with no registered authentication capability, discovery is unmapped unless explicitly exposed. Do not relax deployed discovery for Lens.
- **Identity**: construct `authentication.MicrosoftIdentityPlatform` with `MicrosoftIdentityOptions.TrustForwardedIdentityHeaders` enabled only at the isolated fixture boundary; handle its returned error and include the handler in `Options.Authentication`. This adapter reads unsigned platform headers; merely registering a roster, using outer middleware or adding the handler without trust does not accept Lens's principal.
- **Tenant selection**: use the `tenancy.Header` strategy with `x-cratis-tenant-id`. Tenant membership, if configured, still decides whether the caller can use that tenant.
- **Fixtures**: register `AddUsersProvider` and `AddTenantsProvider` on the builder for local roster data. Provide `identity.User` with `MicrosoftIdentity` for users. No provider means an empty array.

**Not supported in this SDK:** Lens's availability view. It loads `/.cratis/structure` together with the availability model, and this SDK does not serve structure; the SDK's own availability gates still apply. Use the application client for command payloads: the stock catalog supplies `payloadSchema`, not Lens's `schema` field.

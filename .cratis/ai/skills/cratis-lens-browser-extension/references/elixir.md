# Prepare an Arc Elixir host for Lens

- **Discovery**: use `introspection: :anonymous` on the isolated development app to let Lens load the catalogs. `:authenticated` requires a resolved caller, and `false` removes discovery. This setting also gates roster, structure and availability model discovery; it does not make application operations anonymous.
- **Identity**: add `Cratis.Arc.Authentication.MicrosoftIdentityPlatform` to the app's `:authentication` list and set `:trust_forwarded_identity_headers` only on the isolated fixture host. If `:forwarded_identity` has `enabled: true`, the handler uses the signed path without unsigned fallback; use the actual forwarding flow instead.
- **Tenant selection**: use the `:header` resolver in `:tenancy` and keep `x-cratis-tenant-id` as its header. Check membership separately from selection.
- **Fixtures**: implement `Cratis.Arc.Identity.UsersProvider` and `Cratis.Arc.Identity.TenantsProvider` in the development OTP application. Arc discovers the providers there. Return fixture users and tenants; use Settings to add any fixture missing from the response.
- **Availability**: configure `:availability` with the application's definition and sources. `development_tools: :auto` enables model and override routes when Mix is present and the environment is `:dev`. `development_tools: true` explicitly enables them even without Mix; reserve it for isolated local hosts. `false` disables them. The tools are off without availability configuration.

**Not supported by Lens against this SDK:** a command payload form from the stock `payloadSchema` field. Execute commands that need a payload through the application client instead.

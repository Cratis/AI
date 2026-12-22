# Ante onboarding keys

## Contents

- Onboarding contract
- Invitation signing and exchange
- Direct host settings
- Registration limits and copy
- Legal documents
- Durable provisioning outcomes

## Onboarding contract

When `Ante:Onboarding:Enabled` is true, the contract applies the mappings below. Mapped values
win over ordinary configuration; settings the contract leaves unmapped still apply. In
environment-variable form use `__` for `:`.

| Key | Type | Maps to | Notes |
|---|---|---|---|
| `Enabled` | bool | none | Applies the contract. Default `false`. |
| `HostStore` | string | `Ante:HostStores` (one entry) | The application's own Chronicle store. Required unless development mode (then `Application`). |
| `EventStore`, `Namespace` | string | `Ante:EventStore`, `Ante:Namespace` | Optional. Ante's own store and fixed namespace. |
| `PublicBaseUrl` | absolute URL | `Ante:Invitations:Token:PublicBaseUrl` | Where users reach this Ante. HTTPS, or HTTP on loopback. |
| `ApplicationUrl` | URL | `Ante:HostAppUrl` | Where people go when onboarding completes. |
| `SignUp` | `CreateTenant` or `JoinTenant` | `Ante:Registration:Enabled` | `JoinTenant` closes `/register`. |
| `RegistrationEnabled` | bool, default `true` | `Ante:Registration:Enabled` | Always off when `SignUp` is `JoinTenant`. |
| `RegistrationReview` | bool | `Ante:Registration:Review` | When true, holds sign-ups for a decision. False does not override the ordinary review setting. |
| `InvitationTypes` | list | none (runtime check) | List `JoinTenant` or `CreateTenant` or both. Leave unset to allow both; an empty list fails validation. |
| `Personas` | list | none (runtime check) | Grantable personas; ordinal comparison; unset or empty accepts any role unless `AccessControl:DeclarationStores` is set (then declared non-operator roles only). |
| `DefaultLocale`, `AllowedLocales` | string, list | `Ante:DefaultLocale`, `Ante:SupportedLocales` | |
| `Legal:Folder`, `Legal:TermsAndConditions`, `Legal:PrivacyPolicy` | paths | `Ante:Legal:Source=Files`, `Ante:Legal:Files:*` | The folder holds `terms` (or `terms-and-conditions`, `terms_and_conditions`) and `privacy` (or `privacy-policy`, `privacy_policy`) as `.md`, `.markdown`, `.html`, `.htm` or `.txt`; explicit paths win. Omit `Legal` to leave ordinary legal configuration alone. |
| `Secrets:Path` | folder | any key | One file per setting, named like the key with `__` for `:`; trailing newline removed; names starting `.` skipped. |
| `Secrets:SigningKeyFile` | file path | `Ante:Invitations:Token:PrivateKeyPem` | PEM RSA private key, at least 2048 bits. |
| `Secrets:VerificationKeyFile` | file path | `Ante:Invitations:Token:PublicKeyPem` | Optional extra trusted public key. |
| `Development:Enabled` | bool | none | Generate or reuse a local signing key. Rejected with a production-like environment name (`Production`, `Prod`, `Live`, `Staging`, `Stage`, `Preprod`), in Kubernetes or with a non-local `PublicBaseUrl` or `ApplicationUrl`. |
| `Development:DataPath` | folder | none | Location of the local signing key; mount it if the key must persist across restarts. |

The same instance still needs `Cratis:Chronicle:ConnectionString` and `Cratis:MongoDB`, normally
supplied by the runtime (`Cratis:MongoDB:Server`, `Cratis:MongoDB:Database`).

## Invitation signing and exchange

Set token options under `Ante:Invitations:Token` when wiring Ante directly:

- `PrivateKeyPem`: RSA signing key; load from a secret, not a manifest.
- `PublicKeyPem`: optional additional RSA verification key.
- `PreviousPublicKeyPems`: retain public keys during rotation while unexpired links are in use.
- `Issuer`: override the issuer only if both Ante and AuthProxy agree on it.
- `Audience`: override the audience only if both Ante and AuthProxy agree on it.
- `PublicBaseUrl`: public AuthProxy origin; HTTPS except on loopback.
- `Expiry`: token validity interval; choose it to suit how long invitees may redeem a link.

The contract does not carry the exchange trust. Set it under `Ante:Invitations:Exchange` (Stage
Manager and `cratis run` derive it). In Attested mode startup requires `PrivateKeyPem`, `Issuer`
and `Audience` under the token options and the separate attestation trust below:

- `Mode`: `Attested` (default; AuthProxy's signed evidence of the sign-in is required) or `Legacy`
  (the invitation capability alone, no signed evidence; only behind a front end that cannot attest).
- `Attestation:Issuer`: exact issuer in AuthProxy's assertions.
- `Attestation:Audience`: exact audience in those assertions; generated wiring uses Ante's issuer.
- `Attestation:LobbyScope`: the lobby authentication scope shared with AuthProxy; never an organization name.
- `Attestation:PublicKeys` (each `KeyId`, `PublicKeyPem`): AuthProxy's pinned public keys, RSA of at least 2048 bits; never a private key.
- `Attestation:Providers` (each `Key`, `Issuer`, `AcceptableAssurances`): one entry per provider that may complete an invitation; keys must be unique.
- `Attestation:MaximumLifetimeSeconds` (10-60), `Attestation:MaximumAuthenticationAgeSeconds` (1-900): tighten only. `RequireRecipientEmailEvidence`: pair with AuthProxy `Invite:RequireVerifiedEmail`.

## Direct host settings

Match the host and Ante namespaces, including when the store names differ. `Ante:HostStores`
selects distinct trusted producer stores other than Ante's own; each gets a separate inbox and
subscription. Use multiple stores only for one trusted product. `Ante:Audience` and
`Ante:OperatorAudience` are both required; Ante refuses to start without them. Ante only
receives outbox events tagged for `Ante:Audience`. A Stage-rendered application reads the same
key to tag its invitations. In a Performance with onboarding enabled, Stage Manager sets it on both.
Elsewhere, set `Ante:Audience` to the same value on the application and on Ante. Without it the
application starts, but publishing an invitation fails with `LobbyAudienceNotConfigured`. Replies address the request's `from`
audience, falling back to `Ante:OperatorAudience` when no `from` tag exists.

Use a concrete `Ante:HostAppUrl` for join handoff: only organization creation substitutes
`{tenant}`. Keep `Ante:Invitations:RequestsPerMinutePerClient` separate from the registration
limit; it covers invitation stage, exchange and reads, and the live query hubs sharing that budget.
Both use the same forwarded-address policy. Over-budget requests get 429.

Other direct settings below are relative to `Ante:`:

- `EventStore`: keep Ante's event history separate from every host store.
- `Namespace`: use the same fixed namespace as the participating host observers and publishers.
- `InboxSourceStore`: single-store alias; use `HostStores` for host routing instead.
- `Health:HostInboxRecoveryGracePeriod`: tolerate a temporary host-inbox outage before `/healthz` fails; `/healthz/ready` fails immediately.
- `IdentityBackchannelUrl`: use the host's `/in-use` lookup for join invitations.
- `IdentityBackchannelCredential`: bearer secret of at least 32 characters for that lookup; use HTTPS outside Development.
- `HostOutcomeUrl`: use the host's `/outcome` lookup when the lobby needs to consult provisioning status.
- `HostOutcomeCredential`: separate bearer secret for that lookup, with the same length and HTTPS constraints.
- `Organization:ReservedNames`: prevent registration of names set aside by the product.
- `DefaultLocale`: choose the lobby's fallback locale.
- `SupportedLocales`: constrain the locales visitors can select.
- `PathBase`: serve the lobby under a path beside an application on the same host, such as `/lobby`; point AuthProxy's `Invite:Lobby:Frontend:BaseUrl` and `Invite:Lobby:Registration:BaseUrl` under it. Branding paths are within the lobby. Keep `/_invite`, `/.well-known/ante` and health probes at the root; an overlapping path fails startup. With a path base Ante strips forwarded identity (`x-ms-client-principal*`) only from requests outside it, such as `/_invite` and `/.well-known/ante`; requests under it keep those headers. Set `Cratis:Arc:TrustForwardedIdentityHeaders=true` only when the lobby path is reachable solely through the authenticating proxy, which strips client-supplied identity headers and forwards the signed-in identity; never expose Ante's port or the lobby path directly.
- `LogoUrl`: replace the lobby wordmark with an image.
- `CustomCssUrl`: style the lobby with a same-origin HTTP(S) or cross-origin HTTPS stylesheet.
- `PageTitle`: set the browser tab title before the lobby loads.
- `SplashMessage`: set the loading screen's accessible name.
- `SplashHtml`: replace the loading screen only with trusted operator markup.
- `Invitations:UserSetup:Content:<locale>`: set `Title`, `Intro`, `CompletionMessage` or HTTPS `SupportUrl` for member invitations.
- `Invitations:OrganizationSetup:Content:<locale>`: set the same fields independently for organization invitations.

## Registration limits and copy

Set `MaxPerIdentity` to bound organizations registered per sign-in identity in a sliding `Window`.
Keep `Window` positive when the cap is active. `RequestsPerMinutePerClient` is a separate fixed
window by client address; zero turns either limit off. Set `TrustForwardedFor` only when Ante is
reachable exclusively through a proxy that replaces `X-Forwarded-For`.

Use up to 16 distinct `ContextKeys` (letters, digits, `_`, `-`, `.`); keys and values are limited
to 200 characters. Treat recorded `SignupContext` as input, not authority or identity. Under
`Ante:Registration:Content:<locale>` set `Title`, `Intro`, `Highlights` (list), `PricingUrl`,
`LoginUrl` or `CompletionMessage` to customize the relevant copy. Text is literal; Ante tries
exact locale, then language, then English. Use HTTPS or same-origin paths for links, including
`ClosedUrl`.

## Legal documents

Choose Files by default for mounted content. The version is `sha256-` plus the first 16 hex
characters of a SHA-256 over both bodies. The set is read on every request, so a changed mounted file applies without a
restart. A file that cannot be read makes the set unavailable, which blocks onboarding instead of
skipping the legal step. Acceptance is recorded and published as `LegalTermsAccepted` carrying that version; Ante
does not publish `LegalDocumentSetActivated` for a file set.

Choose `InProcess` only when composing a legal source inside Ante or intentionally not presenting
legal terms. Stock Ante supplies no legal step in that mode; a source in a separate host has no effect.

Choose `Inbox` when an authorized host publishes and audits the legal set independently of Ante.
Set `PublisherStore` to one exact `HostStores` entry and `DocumentSetId` to a stable, nonempty,
non-GUID source id. Restrict writes to the publisher's Chronicle outbox. Start Ante and check its
subscription includes `LegalDocumentSetPublished` before publishing; preserve other filters. Append
under the configured source id in the matching namespace, with a positive increasing revision,
a host-managed version, and both complete bodies. Do not reuse a revision or version for different
content. Observe `LegalDocumentSetActivated` from Ante, deduplicate it and wait for the expected
revision before relying on it. Republish the current set if the subscription exists but no set is
active. An identical republish after activation is a no-op. No active set blocks onboarding; if a
new activation races acceptance, the invitee must reload the current set. Archive the exact bodies
for each accepted version.

## Durable provisioning outcomes

Choose `Ante:HostOutcomes:Mode=DurableRequired` only when the host can sign delivery outcomes.
This mode ignores unsigned `OnboardingProvisioningCompleted`; `Disabled` accepts the unsigned
contract and does not subscribe to signed outcome events. Set `Audience`, pin `Keys` by unique
`KeyId` and trusted `Host` (an exact `Ante:HostStores` entry) with RSA `PublicKeyPem` (2048 bits
or longer), and use `MaximumLifetimeSeconds` to bound validity (10–300 seconds).

Append `HostProvisioningAttemptStarted` to the host outbox under the accepted invitation or
registration id, then one terminal event for the same `AttemptId` (a nonempty GUID):
`HostProvisioningSucceeded`, `HostProvisioningFailed` or `HostProvisioningRequiresNewInvitation`.
For failure and new-invitation outcomes, use a generic `ReasonCode` (1–64 lowercase letters,
digits, `-`, `_`, `.`; begins with a letter or digit). The person may see it; never include names,
PII or internal diagnostics.

Sign each `Proof` just before append as a compact JWS with header `alg=RS256`,
`typ=ante-host-outcome+jwt` and `kid` matching the pinned key id. Include each applicable claim
exactly once:

| Claim | Required value |
|---|---|
| `iss`, `aud` | Exact host store and configured outcome audience. |
| `purpose` | `ante-host-provisioning-outcome/v1`. |
| `event_type` | The exact host outcome event name. |
| `operation_id`, `attempt_id` | The source id and event `AttemptId`, both lowercase hyphenated GUIDs. |
| `outcome` | `started`, `succeeded`, `failed` or `requires-new-invitation`, matching the event. |
| `reason_code` | The event's `ReasonCode`, only for `failed` and `requires-new-invitation`. |
| `jti` | Fresh 32 random bytes encoded as unpadded base64url. |
| `iat`, `exp` | Numeric dates; positive lifetime bounded by `MaximumLifetimeSeconds`. |
| `nbf` | Optional numeric date before `exp`, no later than append time plus five seconds. |

Ante verifies proof and host ownership against outbox append time, with five seconds of clock
skew, so late delivery alone does not make a proof expire. The first verified event binds the
attempt id; the first terminal outcome wins. Identical redelivery is a no-op, a contradictory
terminal outcome is quarantined by kind, and a proof ID cannot be reused for a different outcome.
A missing terminal outcome stays pending. Success produces `OnboardingProvisioningConfirmed`.
Rotate by pinning the new public key before signing with it and retaining the previous key until
its outcomes have been delivered.

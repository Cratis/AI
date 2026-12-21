---
name: cratis-onboarding-runtime
description: Use when running, deploying or diagnosing the onboarding runtime of a Screenplay application - Ante (invitations, lobby, self-service sign-up, legal terms), its event contract with the application, a Stage Manager Performance with onboarding, sign-up review and starting new tenants on the default offering. Not for declaring onboarding in the model (use cratis-screenplay-authentication-and-onboarding), writing the emails (cratis-showrunner-herald) or managing environment values and secrets (cratis-environments-and-secrets).
license: MIT
---

# Onboarding runtime: Ante, AuthProxy and Stage Manager

## Contents

- What it is
- When to use it
- How it behaves at runtime
- Default path
- Capability catalog
- Pitfalls
- Verify
- Route near misses

## What it is

A Screenplay model with `authentication` and `onboarding` runs as three parts that read one
contract, derived from the model and a Cratis environment:

| Part | Does |
|---|---|
| **AuthProxy** | The only public entry point. Signs people in with the model's providers, validates invitation links (`/invite/{token}`), signs an attestation of who completed sign-in, and routes Ante's lobby pages (`/lobby`, through a tenantless service, so a person with no organization yet reaches them) and the invitation paths (`/_invite`, `/.well-known/ante`) to Ante. |
| **Ante** | One per application. Turns invitations into signed tokens, serves the lobby and self-service sign-up (`/register`), presents legal terms, records acceptance and publishes outcomes. Sends no email and does not know what a persona may do. |
| **The application** | Owns the persona list, who is invited, delivering the link (through Herald), membership and provisioning. An application rendered from the model already does this. |

The model supplies the structure (providers, personas, invitation types, sign-up, legal files).
`cratis run` and Stage Manager derive the Ante and AuthProxy wiring from that structure or its
Performance equivalent, plus the environment. Configure the rendered application separately where
noted below. Names in examples are illustrative.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp); only the project's languages are installed.

## When to use it

- Running onboarding locally, deploying it with a Performance, or turning on sign-up review.
- Diagnosing an invitation that issues no token, a sign-up that never completes, a Performance
  stuck in `Blocked`, or a new tenant without seats or modules.
- Configuring Ante directly through its onboarding contract (`Ante:Onboarding:*`) when neither
  `cratis run` nor a Performance starts it.

Declaring who may sign up, the invitations and the legal documents belongs in the model, not here.
Set registration limits and copy, Inbox legal mode and signed outcomes directly on Ante; neither
`cratis run` nor a Performance sets them.

## How it behaves at runtime

Ante and the application exchange events only through Chronicle outboxes and inboxes:

1. The application appends `UserInvitedToJoinTenant` or `UserInvitedToCreateTenant` to the outbox
   of **its own event store** (the host store; the only one Ante observes), under a fresh
   invitation id: a lowercase, hyphenated GUID, never reused, also not after revocation or acceptance.
   The event carries an `audience` tag equal to the lobby's `Ante:Audience` (for a Performance,
   `<name>.lobby` unless `onboarding.audience` is set); Ante never sees an untagged invitation.
2. Ante checks the invitation type and the personas against its lists and publishes
   `InvitationTokenIssued` (the token and its expiry) or `InvitationRejected` (a reason) to its own outbox.
3. The application sends the link `/invite/{token}` on AuthProxy's public origin.
4. AuthProxy validates the token, signs the invitee in and exchanges the invitation with Ante,
   carrying a signed attestation of provider, subject and assurance (attested exchange). The lobby
   collects legal acceptance and the organization details.
5. Ante publishes the acceptance (`InvitationToJoinTenantAccepted`, `InvitationToCreateTenantAccepted`
   or `OrganizationRegistrationCompleted`, plus `LegalTermsAccepted` when required). **Accepted means
   published to Ante's outbox, not provisioned.** The application provisions idempotently by event
   source id and event kind (delivery is at least once). A rendered application provisions but does
   not send a confirmation. A custom host that confirms appends `OnboardingProvisioningCompleted` under
   the same id, or uses signed outcomes in `DurableRequired` mode; Ante answers
   `OnboardingProvisioningConfirmed` after verified completion.

Self-service sign-up skips steps 1-3 and ends in `OrganizationRegistrationCompleted`; with review on,
Ante holds it until the application decides (read [sign-up review](references/sign-up-review.md)).

- **Persona and type checks** are Ante's second line of defense: a disallowed invitation type is
  rejected with `InvitationTypeNotAllowed`, a persona outside the list with `PersonaNotGrantable`
  (exact, case-sensitive comparison), and no token is issued. Validate against the model first.
- **`InvitationRejected` is a configuration problem** of whoever invited, never a message to the
  invitee. Only `OrganizationRegistrationDeclined` says a person was turned down.
- **Legal terms** are two documents. Use `terms.md` first and `privacy.md` second: Stage's
  rendered Ante config assigns them by position, but `cratis run` finds privacy by a
  case-insensitive `privacy` substring in the path and takes the first other path as terms.
  File sets are versioned by content and reread on request. An unreadable file blocks onboarding
  rather than skipping consent. Archive each version for consent audit.
- **Attested exchange** is the default. Ante refuses to start without AuthProxy's attestation
  issuer, audience, lobby scope, pinned public keys and trusted providers. The Performance takes
  provider trust from `onboarding.attestedProviders`; it derives the rest.

## Default path

1. Declare `authentication` and `onboarding` in the model; the rendered application handles
   outcomes, email and provisioning. When modeling legal terms, list `terms.md` then `privacy.md`.
2. Inspect `cratis config --requires <model folder>` and supply the provider values and mail
   settings. For local pickup supply a sender but omit the mail host (see Local run).
3. Run `cratis run`; open the reported AuthProxy URL. Ante starts in development mode and
   generates its signing key. Exercise the lobby and check pickup or SMTP delivery.
4. Deploy the rendered image with a [Performance resource](references/performance.md). Enable
   AuthProxy with the model's providers, enable ingress and list its public host, and set
   `application.eventStores[0]` to the rendered host's Chronicle store. Enable onboarding and
   set `onboarding.eventStore: Ante` on a Chronicle isolated for this Performance. Supply an
   `onboarding.attestedProviders` entry per invitation-completing provider and the model's flows,
   grantable personas and legal ConfigMap as applicable. Put `ante.mongodb.server` in the environment.
5. Configure the **application**, not Ante, with `Cratis:Application:PublicBaseUrl` (the AuthProxy
   origin) and `Cratis:Environment:onboarding.email.sender`, `onboarding.email.server.host` and
   `.port` under `Cratis:Environment`. Supply `.username` and `.password` there if using SMTP
   authentication, from secrets rather than the image. Stage Manager does not forward those
   `onboarding.*` settings or set the application's public URL. Verify a real onboarding journey.

## Capability catalog

### Performance `spec.onboarding`

- `enabled`: runs the application's own Ante. Needs `authProxy.enabled`, `ingress.enabled`, `ingress.hosts` and `application.eventStores`; refused for a published Stage application.
- `signUp`: `CreateTenant` (default; a sign-up creates a tenant) or `JoinTenant` (closes self-service registration; invitation only).
- `registrationEnabled`: set `false` to close `/register` while keeping `CreateTenant`; always closed with `JoinTenant`.
- `registrationReview`: holds each completed sign-up for the application's decision; see sign-up review.
- `invitationTypes`: `JoinTenant`, `CreateTenant`; empty allows both. List the model's invitation kinds.
- `personas`: the personas an invitation may grant; empty accepts any. List the model's personas.
- `legal.configMapRef`: a ConfigMap holding `terms.md` and `privacy.md`; omit for no legal step.
- `attestedProviders[]`: `key` (canonical provider identity: lowercase with spaces replaced by hyphens), `issuer` (exact validated issuer; `{tenantid}` once for Entra `common`), `acceptableAssurances` (the values AuthProxy attests, e.g. `oidc` for standard OIDC without a custom assurance). One per provider that may complete an invitation.
- `defaultLocale`, `allowedLocales`: the locales Ante offers.
- `reservedOrganizationNames`: names nobody can claim, compared ignoring case.
- `branding`: `logoUrl` and `customCssUrl` (a path within the lobby, served under `/lobby`, such as `/brand/logo.svg`, or an https URL), `pageTitle`, `splashMessage`, and `assets` (`configMapRef` plus `files`, each key served under `/brand/<key>`).
- `audience`: the audience the lobby answers to and the application addresses invitations to; `<performance>.lobby` when omitted.
- `operatorAudience`: the audience the lobby addresses unrequested events (such as a self-service sign-up) to; the Performance name when omitted.
- `eventStore`: Ante's own store, `ante-<performance>` when omitted. Set `Ante` for rendered observers; the host must use a different store.
- `namespace`: fixed Chronicle namespace for both directions of the contract; use the default for a rendered host.
- `image`: override only when deploying a different Ante image.
- `port`: container and Service port; match the listening port of the chosen image.

### Other Performance fields onboarding depends on

- `authProxy.enabled`, `authProxy.providers[]` (`kind`, `identity`, `credentialsSecretRef`, `scopes`): sign-in; required for onboarding.
- `ingress.enabled`: creates the public ingress to AuthProxy; required for onboarding.
- `ingress.hosts`: the first host supplies the origin for invitation links, lobby and onboarding handoff.
- `application.eventStores`: the first store is the host store Ante observes.
- `environment.name`, `environment.configMapRef` (`key`), `environment.passphraseSecretRef`: where the environment file and its passphrase come from.
- `signingKeys.rotation`: raise to rotate Ante's invitation key and AuthProxy's attestation key together; `signingKeys.retainPrevious` previous public keys stay pinned.

### Environment keys

- `authentication.providers.<Identity>.<key>`: provider values; `EntraId` needs `tenantId`, `clientId`, `clientSecret`; `OpenId` needs `authority`, `clientId`, `clientSecret`; `GitHub`, `Google`, `Apple` need `clientId`, `clientSecret`. Set `invitationCompletion` to `false` to stop a provider completing invitations.
- `ante.mongodb.server`: Ante's MongoDB server; required by a Performance with onboarding.
- `onboarding.lobbyBackendBaseUrl`, `onboarding.registrationBaseUrl`, `onboarding.subjectAlreadyExistsUrl`, `onboarding.tenantClaim`, `onboarding.emailClaim`, `onboarding.attestation.lifetimeSeconds`: optional AuthProxy overrides; set one only to change what is derived. Any account that holds an invitation link can accept it; set the Performance's `onboarding.requireRecipientEmail: true` (needs `attestedProviders`) to bind it to the invited address.
- `onboarding.email.sender`, `onboarding.email.server.host`, `.port`, `.username`, `.password` (a secret): the rendered application's mail server for Herald.

### Direct Ante host options

When hosting Ante yourself, read [Ante onboarding keys](references/ante-onboarding-keys.md) for
the `Ante:Onboarding:*` contract catalog, invitation signing and exchange trust, and ordinary host
configuration. Ordinary settings include:

- `Ante:Registration:Enabled` and `ClosedUrl`: close public registration and optionally show a link to an alternative.
- `Ante:Registration:Review`: hold public sign-ups for a host decision.
- `Ante:Registration:MaxPerIdentity` and `Window`: cap registrations per sign-in identity in a rolling interval; zero disables the cap.
- `Ante:Registration:RequestsPerMinutePerClient`: rate-limit registration by client address.
- `Ante:Registration:TrustForwardedFor`: use the forwarded address for the registration and invitation limits only behind a proxy that replaces client-supplied headers.
- `Ante:Registration:ContextKeys`: allowlist untrusted query parameters to include with the sign-up.
- `Ante:Registration:Content:<locale>`: customize the registration title, intro, highlights, links and completion copy.
- `Ante:Legal:Source`: `InProcess` for a source inside Ante, `Files` for mounted documents, `Inbox` for one trusted publisher's legal stream.
- `Ante:Legal:Files:Folder`, `TermsAndConditions`, `PrivacyPolicy`: choose the mounted terms and privacy documents only in Files mode.
- `Ante:Legal:PublisherStore`: trusted publisher already listed in `Ante:HostStores`; required only in Inbox mode.
- `Ante:Legal:DocumentSetId`: stable non-GUID outbox source id for the set; required only in Inbox mode.
- `Ante:HostOutcomes:Mode`: use `DurableRequired` only when the host publishes signed provisioning attempts and terminal outcomes; `Disabled` permits the unsigned completion contract.
- `Ante:HostOutcomes:Audience`: audience every host proof must bind to; required in signed mode.
- `Ante:HostOutcomes:MaximumLifetimeSeconds`: bound proof lifetime at outbox append time (10–300 seconds).
- `Ante:HostOutcomes:Keys[]`: pin the host's RSA public keys (`KeyId`, `Host`, `PublicKeyPem`); configure only trusted host stores.

### Events the application appends to its outbox

- `UserInvitedToJoinTenant` (`Email`, `TenantName`, `Roles`): invite someone into an existing tenant.
- `UserInvitedToCreateTenant` (`Email`, `Roles`): invite someone to create a tenant; a rendered application has no command for it, the operator appends it.
- `InvitationRevoked`: revoke a pending invitation; same invitation id.
- `InvitationReissueRequested`: a fresh token for a pending invitation; earlier tokens stay valid until they expire.
- `InvitationErasureRequested`: erase the invitation's personal data; Ante answers `InvitationErasureAcknowledged`.
- `OnboardingProvisioningCompleted`: provisioning is durable; same invitation or registration id.
- `OrganizationNameReserved`, `OrganizationNameReleased` (`TenantName`): reserve a name or release every claim to it.
- `OrganizationRegistrationApproved`, `OrganizationRegistrationDeclineRequested` (`Message`): the review decision; registration id.
- `LegalDocumentSetPublished`: publish a complete new terms and privacy set in Inbox legal mode.
- `HostProvisioningAttemptStarted`: report the beginning of a signed provisioning attempt.
- `HostProvisioningSucceeded`: confirm durable provisioning in signed mode.
- `HostProvisioningFailed`: report a terminal failure with a generic reason code in signed mode.
- `HostProvisioningRequiresNewInvitation`: report a terminal failure needing a new invitation, with a generic reason code in signed mode.

### Events Ante publishes to its outbox

- `InvitationTokenIssued` (`FlowType`, `Token`, `ExpiresAt`): send the link.
- `InvitationRejected` (`Reason`): `InvalidInvitationId`, `InvitationIdReused` (mint a new id), `InvalidRecipient`, `InvitationNotPending`, `PersonaNotGrantable`, `InvitationTypeNotAllowed`.
- `InvitationToJoinTenantAccepted`, `InvitationToCreateTenantAccepted`, `OrganizationRegistrationCompleted`: provision the member or tenant.
- `LegalTermsAccepted` (`Version`): record which terms were accepted.
- `OrganizationRegistrationAwaitingReview`, `OrganizationRegistrationDeclined`: sign-up review.
- `OnboardingProvisioningConfirmed`: reconcile acceptances that were never confirmed.
- `InvitationErasureAcknowledged`, `LegalDocumentSetActivated`: erasure done; an Inbox legal set is active.

### Local run

- `cratis run`: starts Ante on AuthProxy's loopback network, observing `Application` from `Ante`. It configures attested providers and mounts the selected legal files (missing files stop the run). Self-service registration opens only with a model `signup` line.
- `--auth-port <PORT>`: change the host port of AuthProxy's application entry.
- `--lobby-port <PORT>`: change AuthProxy's second host port, for the onboarding lobby; keep the same hostname so sign-in is shared.
- `--authproxy-tag <TAG>`: select a different AuthProxy image tag when testing the authentication stack.
- `--ante-tag <TAG>`: select a different Ante image tag when testing the lobby.
- Mail: with no `onboarding.email.server.host`, CLI preflight skips **all** `onboarding.email.*` requirements and selects pickup (`.eml` files under `.cratis/local/mail`). The rendered application still checks for `onboarding.email.sender` at startup; set it even for pickup. With a host present the CLI checks the SMTP environment keys and uses SMTP.

### Default offering

- `offering <Name>`: use for a self-service product that grants seats and modules from a published default after provisioning. Stage retries starting the offer separately; an unavailable catalog does not hold up provisioning or welcome email. See [default offering](references/default-offering.md) for failure and recovery; for C#-only hand-wiring, see Default offering in your language reference.

### Checks

- `cratis config --requires <model folder>`: everything the model needs from the environment with whether each is set, values never printed; exits non-zero while anything is missing.
- `cratis config --missing <model or key list>`: only the missing keys; exits non-zero when any; `-e <name>` picks the environment.

## Pitfalls

- Treating `Accepted` as provisioned, or provisioning without idempotency on event source id and kind.
- Reusing an invitation id after revocation, acceptance or rejection: mint a new one.
- `OnboardingEnvironmentIncomplete`: check the app's own sender and SMTP configuration, not Ante's. `PublicBaseUrlNotConfigured`: set the app's AuthProxy origin for invitation and welcome links.
- `Ready` but no outcomes: confirm the first application store matches the running app, and Ante's store is `Ante` for rendered observers. Never share that store between Performances.
- Putting signing or provider secrets in manifests or command lines: use mounted secrets or `credentialsSecretRef`.
- Answering `InvitationRejected` with a message to the invitee: fix the invitation or the configuration.
- Turning on development mode anywhere shared: Ante refuses; do not work around the guard.

## Verify

1. `cratis config --requires <model folder> -e <name>` reports no missing required keys, except SMTP keys intentionally omitted for local pickup. Verify the sender separately in pickup mode.
2. `kubectl get performance <name> -o jsonpath='{.status.phase}'` is `Ready`, and `{.status.missingEnvironmentKeys}` is empty.
3. Open a delivered invitation through AuthProxy, sign in, accept the expected legal set and verify membership in the application. A configured welcome email links back to AuthProxy.
4. An invitation for a persona outside the model produces `InvitationRejected` with `PersonaNotGrantable` and no token.
5. A redelivered acceptance provisions nothing twice: one accepted invitation gives one member.
6. No secret value appears in a manifest, the status, a log or the transcript; project fields instead of `kubectl get -o json` on pods or Secrets.

## Route near misses

- The model's `onboarding` block and its environment keys: `cratis-screenplay-authentication-and-onboarding`.
- Environment commands and secrets providers: `cratis-environments-and-secrets`.
- The invitation, welcome and declined emails: `cratis-showrunner-herald`.
- Running the rendered application locally: `cratis-stage-run-sandbox`.
- Box Office beyond the default offering (offers, seats, entitlements): Showrunner's Box Office documentation.
- Chronicle itself in a cluster: `cratis-chronicle-deploy-kernel`.

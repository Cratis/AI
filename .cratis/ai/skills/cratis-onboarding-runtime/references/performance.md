# Performance resource

## Contents

- Manifest
- Configure the rendered application
- Fields that decide behavior
- Created resources
- Status
- Signing keys

## Manifest

Use a Chronicle dedicated to this Performance. Prepare these inputs in its Kubernetes namespace:

- `chronicle-connection` Secret with `connectionString`.
- `crm-environment` ConfigMap with `production.yaml` supplying `ante.mongodb.server`. If the
  MongoDB URI contains credentials, resolve it through the environment's secrets provider.
- `crm-google` Secret with `clientId` and `clientSecret`.
- `crm-legal` ConfigMap with `terms.md` and `privacy.md`.

Use DNS and TLS for the AuthProxy host and register `https://crm.example.com/signin-google` with
Google. This example uses CreateTenant sign-up and standard Google OIDC assurance; match the
model's flows, provider and personas when adapting it.

```yaml
apiVersion: showrunner.cratis.io/v1alpha1
kind: Performance
metadata:
  name: crm
  namespace: apps
spec:
  chronicle:
    connectionSecretRef:
      name: chronicle-connection
  application:
    image: registry.example.com/crm
    eventStores: [Crm]
  environment:
    name: production
    configMapRef:
      name: crm-environment
  authProxy:
    enabled: true
    providers:
      - kind: Google
        identity: Google
        credentialsSecretRef:
          name: crm-google
  onboarding:
    enabled: true
    eventStore: Ante
    attestedProviders:
      - key: google
        issuer: https://accounts.google.com
        acceptableAssurances: [oidc]
    personas: [Administrator, Member]
    legal:
      configMapRef:
        name: crm-legal
  ingress:
    enabled: true
    className: nginx
    hosts: [crm.example.com]
    tlsIssuer:
      name: letsencrypt
```

## Configure the rendered application

Stage Manager strips `onboarding.*` from the files mounted into the application. It does not set
`Cratis:Application:PublicBaseUrl` for the app. Supply both mail and URL in the application's
configuration. For example, merge these nonsecret settings into the application `appsettings.json`
before packaging, using a private SMTP relay that accepts mail only from trusted workloads.
Keep the app's `Cratis:Chronicle:EventStore` set to `Crm` to match the manifest:

```json
{
  "Cratis": {
    "Application": {
      "PublicBaseUrl": "https://crm.example.com"
    },
    "Environment": {
      "onboarding.email.sender": "welcome@crm.example.com",
      "onboarding.email.server.host": "mail-relay.apps.svc.cluster.local",
      "onboarding.email.server.port": "25"
    }
  }
}
```

For authenticated SMTP, supply `onboarding.email.server.username` and
`onboarding.email.server.password` under `Cratis:Environment` through an application configuration
provider that reads deployment secrets. Do not put them in the image or the manifest. Use port 465
for implicit TLS; the rendered application selects STARTTLS on other ports with a username, and
no TLS otherwise. Verify that the relay is reachable and a real invitation email links to AuthProxy.

## Fields that decide behavior

- Chronicle: use `chronicle.connectionSecretRef` for an existing connection Secret; otherwise use `productionRef` for an operator-managed Chronicle. The Secret is mounted as a file, never copied. `application.eventStores[0]` must match the app's configured store (`Cratis:Chronicle:EventStore`); set `onboarding.eventStore: Ante` so the rendered app receives Ante's outcomes.
- `environment.configMapRef` holds `<name>.yaml` unless `key` says otherwise. `passphraseSecretRef` is only for a passphrase environment. Azure Key Vault uses the operator's workload identity; HashiCorp Vault uses Kubernetes auth with the operator's service account and `VAULT_K8S_ROLE`; both are chart values.
- `authProxy.providers` carry `kind` and `identity` matching the model, optionally `credentialsSecretRef` (an existing Secret for `clientId` and `clientSecret`) and `scopes` (win over a `scopes` environment key). Use `onboarding` for the model's sign-up mode, invitation types, personas and legal files.
- `onboarding.attestedProviders`: include each provider that can complete an invitation, with canonical `key`, exact validated `issuer` (`{tenantid}` allowed once) and permitted `acceptableAssurances`. Without entries the operator runs Ante's weaker legacy exchange instead of the attested one.

## Created resources

For the Performance named `crm`:

| Resource | Name | Notes |
|---|---|---|
| Deployment and Service | `crm-app`, `crm-authproxy` (when enabled), `crm-ante` (when onboarding) | ClusterIP; Ante has one replica. |
| Ingress | `crm` | Every host routes to AuthProxy only; certificate from cert-manager. |
| Secrets | `crm-app-environment`, `crm-authproxy-environment`, `crm-ante-secrets`, `crm-signing-keys` | Mounted content and generated keys. TLS lands in `crm-tls`. |

AuthProxy gets one file per environment key it needs in `/run/secrets/cratis`; Ante gets one file
per setting (`__` for `:`) in `/run/secrets/ante`; the application gets the remaining keys in
`/run/secrets/cratis`. Pods roll when mounted content changes, via a keyed hash annotation that
reveals nothing about a value. Ante's own MongoDB server comes from the environment key `ante.mongodb.server`.

## Status

| Field | Meaning |
|---|---|
| `phase` | `Pending`, `Blocked` (nothing is applied; running Deployments are left as they are), `Progressing`, `Ready` or `Expired`. |
| `publicUrl` | `https://` and the first ingress host; not proof of working DNS, TLS or sign-in. |
| `missingEnvironmentKeys` | Keys the environment lacks while `Blocked`. |
| `conditions` | `SpecValid`, `ChronicleConnection`, `EnvironmentResolved`, `ProviderCredentialsResolved` (with `credentialsSecretRef`), `EnvironmentComplete`, and per component `ApplicationReady`, `AuthProxyReady`, `AnteReady`. |
| `signingKeys` | Key ids in use, rotation counter applied, previous public keys pinned. |

Conditions and status never contain a secret value. An unresolved environment is reported in
`EnvironmentResolved` with a message naming the key and the provider.

## Signing keys

The operator generates the key Ante signs invitations with and the key AuthProxy signs
attestations with, in `crm-signing-keys`. Raise `spec.signingKeys.rotation` to rotate both. The
public half of each replaced key stays pinned (`signingKeys.retainPrevious`, two by default), so
Ante verifies invitations signed with a previous key.

The operator points AuthProxy's lobby backend (`/_invite`, `/.well-known/ante`) at the Ante Service
and derives AuthProxy's onboarding URLs, issuer, audience and attestation key from the first ingress
host; set `onboarding.lobbyBackendBaseUrl` in the environment only to override the backend.
It also adds a tenantless AuthProxy service `lobby` with path prefix `/lobby` on Ante's Service (the
application service becomes `Default`), sets `onboarding.lobbyFrontendBaseUrl` to `https://<host>/lobby/`,
and runs Ante with `Ante__PathBase=/lobby` and forwarded identity trusted.

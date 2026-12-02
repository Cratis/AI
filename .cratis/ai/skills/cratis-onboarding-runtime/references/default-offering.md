# Default offering

A self-service product can start a new tenant on an offer already published by its operator.
The product grants the initial entitlement and notifies the operator; later operator decisions can
supersede the initial entitlement. Prefer Screenplay's `offering <Name>` for a rendered application.

## Rendered flow

Stage declares the named default and Box Office reports it as `DefaultOfferingDeclared` when it
changes. A separate reactor consumes `OnboardingTenantProvisioned` and starts the offer. If it
fails, the reactor throws so Chronicle retries that delivery independently: tenant provisioning
and welcome email do not wait for the catalog. Check that the product subscribes to the correct
operator's store (see Default offering in the C# reference for the override).

## Start a tenant

After the product creates the tenant, the start resolves the named offer in the operator's
published catalog and writes two facts, in order:

- records `TenantStartedOnDefaultOffering` in the tenant's own stream, so the tenant has the offer's
  included seats and modules at once, with no trial;
- publishes `TenantStartedOnOffer` to the operator, with the offer's name, included seats and
  modules.

The product hosting the tenant starts it in the product's own event store, scoped to the tenant's
namespace. The entitlement goes to the tenant's stream and the notification to the product's outbox;
nothing is written directly to the operator's store. To inspect a started tenant, read the product's
store, not the operator's.

A later operator decision such as `SeatCapacitySet` or `ModuleRevoked` supersedes what the tenant
started with: the newest decision wins.

## Failures

| Failure | Meaning | Action |
|---|---|---|
| `DefaultOfferingNotDeclared` | The product declared no default offering. | Set `offering <Name>` in the model. |
| `DefaultOfferingNotPublished` | The operator has not published an offer with that name, or withdrew it. The name compares ignoring case. | Publish the offer; retry. |
| `TenantNotStarted` | An append failed. The entitlement may already exist. | Inspect both writes; fix the failure and retry. |

The offer lookup runs before either idempotency check, on every attempt. A missing or withdrawn
offer can therefore block even a retry of an already-started tenant. If the tenant is entitled but
its notification is missing, restore the intended published offer and retry with the same tenant
and organization: the entitlement stays unchanged and the missing notification can be appended.
Keep the offer's terms stable during recovery; the notification uses the catalog seen by that retry,
not the saved entitlement. If both writes already exist, a retry with a resolvable offer reports
`AlreadyStarted` and adds neither fact again. Changing the default does not re-entitle a tenant.

## Verify

1. Before the operator publishes the offer, a rendered tenant can provision and receive welcome
   mail, but does not get the default entitlement.
2. Publish the offer. Check one entitlement in the tenant namespace and one operator notification
   in the product outbox after retry. Redelivery with the offer still published adds neither again.

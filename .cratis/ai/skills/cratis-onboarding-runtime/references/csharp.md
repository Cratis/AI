# C# onboarding host

## Default offering

Use the model's `offering <Name>` for a rendered app; do not register it a second time. For a
hand-wired app, reference `Cratis.Showrunner.BoxOffice` and `Cratis.Showrunner.BoxOffice.Offering`.
Register Box Office alongside the Cratis host and declare the offer with the operator's product ID:

```csharp
using Cratis.Showrunner.BoxOffice.Contracts.Offering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

builder.AddBoxOffice(options =>
{
    options.ProductAudience = "<product-audience>";
    options.OperatorAudience = "<operator-audience>";
});
builder.Services.AddBoxOfficeOffering(offering => offering
    .Product(Guid.Parse("6f9b2d3e-4f7a-4c52-9a4f-3c3f1d2a9e10"))
    .Seats(SeatLicensing.PerUser)
    .DefaultOffering("Starter"));
```

Declaration options:

- `Product`: set the product identity that the operator recognizes.
- `Seats`: choose `PerUser` to license people (list roles only to restrict who needs a seat), or `NotLicensed` for unrestricted use.
- `DefaultOffering`: name the offer as published in the operator's catalog.
- `Module`: declare an entitlement-controlled module by stable key and display name.
- `Requires`: name modules that must also be granted; use the declared keys.
- `Owns`: name code namespaces governed by the module gate.
- `TrialDays`: offer a trial of the module for the chosen number of days.
- `Availability`: choose `Included` for all tenants, `Paid` for grants or purchase, `Preview` for early access, or `Coming` to announce without access.
- `Meter`: identify measurable usage by key, display name and unit; enable `hasConcurrencyLimit` only to also cap simultaneous work.
- `Build`: validates and materializes the declaration; the registration calls it for you and throws `InvalidOffering` for an invalid declaration.

- `BoxOfficeOptions.ProductAudience` and `BoxOfficeOptions.OperatorAudience` are required: the host
  refuses to start without them. Box Office receives only what its operators address to the product
  audience and addresses everything it reports to the operator audience.
- For a product whose operator is not `Direct`, also set `BoxOfficeOptions.OperatorStores` in the
  same registration, e.g. `options.OperatorStores = ["CatalogOperator"];` next to the audiences. This selects the stores whose decisions Box Office
  receives, including offer publications. It does not move where the product writes its own facts.
  If Stage owns the registration, leave it intact and apply the override in the app's adjustable
  startup scaffold with `builder.Services.PostConfigure<BoxOfficeOptions>(options => options.OperatorStores = ["CatalogOperator"]);`
  (`BoxOfficeOptions` is in `Cratis.Showrunner.BoxOffice`).
- With `AddCratis` or `AddCratisChronicle`, Box Office and the offering default to the application
  event store; with only the Chronicle client they fall back to `ChronicleClientOptions.EventStore`.
  Override `BoxOfficeOptions.EventStore` and `OfferingOptions.EventStore` only to use a dedicated
  product store; keep them aligned. `HeraldOptions.EventStore` separately overrides the mail store.
- `OfferingOptions.OperatorAudience`: audience on every outbox report to the operator; required, defaults to `BoxOfficeOptions.OperatorAudience`.
- `OfferingOptions.RetryInterval`: tune reattempts of the startup declaration report, not tenant starts.

Inject `IDefaultOffering` (namespace `Cratis.Showrunner.BoxOffice.Offering.Starting`) into a
separate reactor that runs after durable tenant creation. Call
`StartTenant(tenant, organization, cancellationToken)` with the tenant namespace name and the
stable organization ID. Let failures reach Chronicle so it can retry separately from provisioning
and email. With a published offer, expect `TenantStart.Started` on a successful start, or
`TenantStart.AlreadyStarted` if the notification already exists. A failed call may have granted
entitlement without notifying the operator; see the default offering reference for recovery.

## Ante events

Use `Cratis.Ante.Contracts` for observers of Ante outcomes. The event types default to the store
`Ante`; for a hand-wired observer of another Ante store, explicitly annotate the observer with
`[EventStore("DirectLobby")]` using the actual store name. Match Ante's fixed namespace. Do not
register mirrors of the same event identities alongside the contract types.

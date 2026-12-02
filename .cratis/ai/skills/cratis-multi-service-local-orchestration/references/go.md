# Go local multi-service wiring

Read the injected URI and store name from the environment. Connect with
`chronicle.Dial(ctx, chronicle.WithConnectionString(uri))` and get the service's
store with `client.EventStore(ctx, chronicle.StoreName(storeName))`; check both
errors before serving requests. Supply the assigned MongoDB URI and database only
if the service reads MongoDB directly. See `cratis-chronicle-connect-application`
for registry, lifecycle and certificate configuration.

Not supported in this SDK: defining a Chronicle Aspire resource — use Docker Compose
or have a C# AppHost start the service and inject its addresses.

# Java local multi-service wiring

Read the injected URI and store name from the environment. Open one
`BlockingChronicleClient.connect(ChronicleOptions.fromConnectionString(uri))` and
use `client.getEventStore(storeName)`. Pass the assigned MongoDB URI and database
to the application's read-model integration only if it queries MongoDB directly.
See `cratis-chronicle-connect-application` for lifecycle, readiness and certificate
configuration.

Not supported in this SDK: defining a Chronicle Aspire resource — use Docker Compose
or have a C# AppHost start the service and inject its addresses.

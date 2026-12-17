# Availability in Java

Arc.Kotlin decides availability for a Java Spring host once the application declares an `AvailabilityOptions` bean; without it everything is available. Stage does not render a model's `available` or `provide` lines into Java, so carry them over by hand.

- `new AvailabilityOptions(definition, audienceSource, suspensionSource)` with an `AvailabilityDefinition` of `audiences`, `blocks`, `scopes` (every part under a package) and `parts` (a command or query by fully qualified name).
- Gate a command class with `@AvailableFor(audiences = {"Plus", "Admin"})`, `@AvailableNot(audience = "Trial")` or `@AvailableWith(block = "Paid")`; stacked declarations must all hold.
- `AudienceSource`, `SuspensionSource` and the definition's `values` are Kotlin `suspend` functions, awkward to implement in Java. Use `InMemoryAvailability` (audiences, suspension and change notification), or write the sources in Kotlin.
- A refused part answers 403 with `isAuthorized: false` and `authorizationFailureReason` `NotAvailable` or `Suspended`. A source that throws answers 503 with `isRetryable`, never a denial.
- `GET /.cratis/availability` is the observable query of what is not available to the caller.

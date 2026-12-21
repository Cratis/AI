# Register adjacent event generations from Java

Use the Chronicle JVM client. Keep the two annotated payloads and a concrete migration in the application's discovered artifacts. Names below are illustrative; use the deployed ID, not a new ID derived from a renamed Java class. `@EventType` defaults to the simple class name and generation 1. Each listing member below belongs to the same enclosing class.

```java
import io.cratis.chronicle.events.EventType;
import io.cratis.chronicle.events.migrations.EventTypeMigration;
import io.cratis.chronicle.events.migrations.EventTypeMigrationBuilder;

public class ShippingEvents {
    @EventType(id = "ParcelRouted")
    public record RoutedV1(String lane, String depotBin, String parcel) {}

    @EventType(id = "ParcelRouted", generation = 2)
    public record RoutedV2(String route, String depot, String bin, String mode, String parcel) {}

    public static class RoutingMigration extends EventTypeMigration<RoutedV2, RoutedV1> {
        public RoutingMigration() { super(RoutedV2.class, RoutedV1.class); }

        @Override
        public void upcast(EventTypeMigrationBuilder<RoutedV2, RoutedV1> b) {
            b.renamedFrom("route", "lane")
             .split("depot", "depotBin", ":", 0)
             .split("bin", "depotBin", ":", 1)
             .defaultValue("mode", "ground");
        }

        @Override
        public void downcast(EventTypeMigrationBuilder<RoutedV1, RoutedV2> b) {
            b.renamedFrom("lane", "route").combine("depotBin", ":", "depot", "bin");
        }
    }
}
```

- **Direction and identity:** the public no-argument migration constructor passes the newer class first. Downcast reverses the builder's type arguments. Registration rejects nonadjacent generation numbers; for generation 3 retain this migration and add a 3-from-2 pair under the same ID.
- **Paths:** the Java overloads take serialized property names, target first (for example, `b.renamedFrom("dispatch.route", "dispatch.lane")` for nested paths). Strings are not compiler-checked. Define one operation per target: another assignment to that key replaces the first.
- **Pass through:** `parcel` needs no declaration. If a direction needs no transformations, leave its body empty. `toJson()` on an empty builder returns `"{}"`; these methods build registration documents, not per-event callbacks.
- **Values:** use the constant only if all historical parcels really traveled by ground. Check that the compound code has exactly two parts and neither component contains the separator; test `D4:08` → `D4`, `08` and back. Test null, missing and malformed inputs before accepting the mapping.
- **Protection:** carry property protection to its new location (for example, `@Pii String recipient` on a record component, importing `io.cratis.chronicle.compliance.Pii`). Verify target schema and authorized delivery; a rename alone does not declare classification.
- **Startup:** normal discovery registers event types and migrations together, including the schemas of the migration endpoints. With a configured blocking client, `client.getEventStore("shipping").awaitRegistration()` waits for the first pass; if automatic registration is disabled, use `store.registerAll()` on the blocking store instead. Registration completion is not backfill completion.

## Verify delivery

Replay a real old payload and append a new one; verify delivered generation and values separately. In a reactor or reducer, `context.getEventType().toString()` gives the delivered type as `id+generation`, for example `ParcelRouted+2`; `context.getAppendedGeneration()` is the generation at append time, or `null` when the kernel does not report it.

## Not supported in this SDK

- **Directional or bidirectional value tables:** no Java builder method for either. Keep stored codes stable and translate at the reader boundary, or have a client with value-map support own registration if the stored representations must differ. A constant is not a conditional mapping.
- **Additional generation-validation switch:** the client always asks the kernel to validate the generation chain, so an incomplete chain fails registration; the adjacent-edge check still applies. Check registration results, inspect the registered chain and exercise historical fixtures in both directions.
- **Pinned observer generation:** compatibility delivery does not pin. Annotate the reactor or reducer class with `@GenerationDelivery(EventGenerationDelivery.Pinned)` (`io.cratis.chronicle.observation`) to get each event in the generation its handler declares. Pinning needs a kernel that supports it. Test delivery during catch-up and live processing. A pinned reactor whose live and replay handlers use different generations of one event type is rejected.

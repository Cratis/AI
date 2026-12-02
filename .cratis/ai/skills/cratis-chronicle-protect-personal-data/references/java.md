# Protect a technician's contact number in Java

Use `io.cratis:chronicle`. There is no compliance plugin to register: the client sends classification metadata when it registers event and read-model schemas. Names below are illustrative. Given a configured `io.cratis.chronicle.java.BlockingChronicleClient`, select the store **and namespace** before taking its services:

```java
var store = client.getEventStore("Repairs", namespace).unwrap();
var log = store.getEventLog();
var models = store.getReadModels();
var compliance = store.getCompliance();
```

## Classify both sides of the projection

```java
import io.cratis.chronicle.Subject;
import io.cratis.chronicle.compliance.Pii;
import io.cratis.chronicle.events.EventType;
import io.cratis.chronicle.readModels.ReadModel;

@EventType
record ContactAssigned(String technicianId,
    @Pii(description = "Reach the assigned technician") String phone) {}

@ReadModel
record RepairContact(String id, @Subject String technicianId,
    @Pii(description = "Reach the assigned technician") String phone) {}
```

Mark reducer outputs the same way. For a composite whose fields are *all* personal, use `@Pii record ContactDetails(String phone, String email) {}` as the property type; the type marker also works on a reusable personal concept. For a mixed nested object mark only its personal fields. `description` is optional (empty by default); never put personal values in it. Do not mark an event source ID type or use the phone as an ID.

For retained secrets **instead of** personal data, use `io.cratis.chronicle.confidentiality.Encrypted`, e.g. `@Encrypted(description = "Dispatch credential") String credential`. Subject scope is the default, but even that key is not erased by PII key deletion. Use `scope = EncryptionScope.Namespace` or `EncryptionScope.Global` only for deliberate namespace-wide or installation-wide key sharing (`EncryptionScope` is in the same package). Do not combine the two classifications, including via a field's type.

## Append and read

The bridges below are blocking static methods in `io.cratis.chronicle.java`. Here the repair ID routes the event but the technician owns the phone:

```java
var options = new AppendOptionsBuilder().subject(technicianId).build();
EventLogJavaBridge.append(log, repairId, new ContactAssigned(technicianId, phone), options);
var contact = ReadModelsJavaBridge.getInstanceByKey(models, RepairContact.class, repairId);
```

When source and subject coincide, pass `null` for options. Query only after authorization; a missing instance is `null`. Verify with a synthetic number that the event and destination are protected at rest and the managed query returns the number. Plaintext passing through is not evidence of encryption.

For a single-owner raw, cached or watched instance that still needs release, use the returned object. The typed helper uses a populated `@Subject` property, otherwise `id` (case-insensitive); without either it returns the instance unchanged. Collection release resolves each instance separately:

```java
var released = ReadModelsJavaBridge.release(models, rawContact);
var releasedContacts = ReadModelsJavaBridge.releaseMany(models, rawContacts);
```

If a typed object would lose ownership metadata, do not deserialize into it first. Use the original JSON with the matching classified schema and resolved subject. Preserve `__subject` and per-property `__subjects` for multi-person documents; never substitute the repair ID for every owner:

```java
String releasedJson = ComplianceServiceJavaBridge.release(compliance, technicianId, schemaJson, rawJson);
```

## Erase or redact

After scope and approval checks, `ComplianceServiceJavaBridge.deleteEncryptionKey(compliance, technicianId)` requests subject erasure. Re-query rather than inspecting a previously released object. Verify other subjects remain readable. Propagate failures; the call does not return a coverage report. It does not remove plaintext copies.

If the approved scope is event content rather than a person's key, choose **one** redaction instead:

```java
EventLogJavaBridge.redact(log, sequenceNumber, reason); // one event
EventLogJavaBridge.redactForEventSource(log, repairId, reason, List.of(ContactAssigned.class));
```

An empty type list selects **all** event types for that source. A source is not necessarily a subject. For new causation metadata, have the kernel operator set `events.causationPropertyRetention` to `Omit`; neither that setting nor erasure cleans existing causation values.

## Not supported in this SDK

- No custom classification-provider hook: express policy on fields or reusable types and verify the registered schemas.
- No event-field subject inference: `@Subject` is for model release; pass the append subject explicitly when it differs from the source ID.
- No erased-property paths on application event reads: never treat an empty string as proof of erasure; delegate path-aware inspection to a supporting service.
- No application operation to lift the erasure fence: leave it intact or delegate separately approved new-key provisioning to a supporting service. A new key cannot recover old ciphertext.

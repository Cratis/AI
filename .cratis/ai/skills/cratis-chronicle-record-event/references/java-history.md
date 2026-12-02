# Inspect and maintain event history from Java

## Read and correct

```java
var raw = store.unwrap().getEventLog();
var weighed = log.getForEventSourceIdAndEventTypes(parcelId, ParcelWeighed.class);
var since = EventLogJavaBridge.getFromSequenceNumber(raw, position, parcelId, List.of(ParcelWeighed.class));
boolean exists = log.hasEventsFor(parcelId);
long tail = log.getTailSequenceNumber(parcelId);
long next = log.getNextSequenceNumber();
long relevantTail = EventLogJavaBridge.getTailSequenceNumberForObserver(raw, ParcelReactor.class);
```

Use `log.getFromSequenceNumber(position)` for an unfiltered scan, or pass a source ID. `getTailSequenceNumber()` is the whole sequence tail. Neither bounds query reserves a position. Match the returned context, position and payload before considering an uncertain write confirmed.

Normally append the new business fact to the same source. To compensate a specific position, use `var result = log.compensate(position, new WeighingWithdrawn("Scale reset"));` and check acceptance; the declared compensation inherits the original route and subject. Optional `CompensateOptions` carries correlation, tags, occurred time and causes.

- Close a stream: `boolean closed = EventLogJavaBridge.completeStream(raw, "Weighing", scaleRunId);`.
- Erase content: `log.redact(position, reason)` or `log.redactForEventSource(parcelId, reason, ParcelWeighed.class)`; omitting the type filter targets the whole source.
- Submit a copy: `String jobId = log.copyForEventSource(parcelId, targetId, ParcelWeighed.class);` omit types for all. Track the job rather than treating submission as completion.

## Import

```java
var result = log.importEvents(entries.stream()).join();
if (!result.isSuccess() || result.getRejectedCount() != 0) {
    inspect(result.getState(), result.getFailureReason(), result.getRejections());
}
```

Pass a Java `Stream` or `Flow.Publisher` of ordered `EventForEventSourceId` entries. The full constructor takes source ID, payload, stream type, stream ID, source type, plain tags, occurred, subject, causation, declared source class (KClass), declared stream name, correlation UUID, caused-by identity, generation, source sequence number and idempotency key. Use a stable entry key when repeating an import; source positions are provenance, not destination positions. Inspect staged, committed and already-appended counts, first/last position and indexed rejections. Handle exceptional future completion too.

`new ImportOptions(OnInvalidEvent.Skip)` commits valid entries and reports invalid ones; default `Reject` commits nothing on invalid input. Remaining constructor arguments in order: wait for commit (true; false returns before durability), chunks in flight (4), events per chunk (unset), import ID (unset), attempts per chunk (5). For one-shot progress use `log.importEvents(entries.stream(), options, this::reportProgress)`.

```java
var session = log.beginImport(options).join();
try (var watch = session.onProgress(this::reportProgress)) {
    saveImportId(session.getImportId());
    session.add(entries).join();
    inspectResult(session.complete().join());
} finally {
    session.close().join();
}
```

An unfinished closed session remains reattachable. `log.beginImport(savedId, options).join()` reconnects: skip the original input prefix counted by `session.getEventsAcknowledged()` before adding more. `add` accepts a list, stream or publisher. `abandon().join()` discards staged input before commit; it is not a reversal of a completed import. Session failures complete the future exceptionally with `ImportCouldNotBegin` (cannot start or reattach, for example an unknown ID or another sequence), `ImportChunkRefused` (the kernel refused a whole chunk), `ImportWasAbandoned` (use after `abandon()`) or `ImportsNotSupported` (the kernel has no import support).

## Seed startup facts

```java
@Seeder
public class ScaleSetup implements ICanSeedEvents {
    public void seed(IEventSeedingBuilder builder) {
        builder.forEventSource("scale-07", List.of(new ScaleInstalled()));
        var demo = builder.forNamespace("demo");
        EventSeedingScopeBuilderJavaBridge.forEventType(demo, ParcelWeighed.class,
            "parcel-01", List.of(new ParcelWeighed(420)));
    }
}
```

`forEventSource` accepts mixed event types. For a homogeneous unscoped list use `EventSeedingBuilderJavaBridge.forEventType(builder, eventClass, sourceId, events)`. Include the seeder in artifact discovery or run it explicitly with `EventSeedingServiceJavaBridge.seed(store.unwrap().getSeeding(), new ScaleSetup())`. Keep IDs, content and intended multiplicity stable across startup; removing a declaration does not delete previously seeded history.

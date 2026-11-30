# Inspect a Java observer

Start in Workbench: select the accepted write's store and namespace, open **Observers**, match the observer ID and sequence, and read its last handled position. The Java blocking facade has no registration-list or checkpoint read. For supporting evidence in a worker, use its configured `BlockingChronicleClient` and the synchronous Java bridges; do not construct a Kotlin continuation or register the observer again.

## Correlate the tail, partition and job

Names are illustrative. The following fragments share scope; `storeName`, `namespace`, `sequenceId`, `observerId`, `partitionKey` and (if investigating a job) `jobId` identify the incident. Import the bridges from `io.cratis.chronicle.java`.

```java
var scoped = client.getEventStore(storeName, namespace);
var store = scoped.unwrap();
var sequence = scoped.getEventSequence(sequenceId);
long sequenceTail = sequence.getTailSequenceNumber();
```

The tail covers all sources by default; `sequence.getTailSequenceNumber(sourceId)` narrows it to one source. Neither is an observer checkpoint. If the observer consumes the **event log** and its class is available, read the tail for event types identified from its handler parameters:

```java
long relevantTail = EventLogJavaBridge.getTailSequenceNumberForObserver(
    store.getEventLog(), observerClass);
```

Use actual positions only (zero is valid; `-1`, `-3` and `Long.MAX_VALUE` are reserved). A matching tail does not prove this partition succeeded.

```java
var failures = FailedPartitionsJavaBridge.getFor(store.getFailedPartitions(), observerId);
for (var failure : failures) {
    if (!partitionKey.equals(failure.getPartition())) continue;
    var latest = failure.getLastAttempt();
    if (latest != null) {
        System.out.println(failure.getId() + " " + failure.getObserverId() + " " + latest.getOccurred());
    }
}
```

Pass `observerClass` instead of `observerId` to resolve the ID from the declaration. `getAttempts()` returns the history oldest first; `getLastAttempt()` is null for an empty history. Inspect `getMessages()` and `getStackTrace()` privately, not in incident output. Use Workbench for the attempt position: the attempt's Kotlin inline sequence number has no ordinary Java getter. No matching row means no recorded match, not successful handling.

```java
var jobs = store.getJobs();
var candidates = JobsServiceJavaBridge.getJobs(jobs);
var job = JobsServiceJavaBridge.getJob(jobs, jobId);
if (job != null) {
    var steps = JobsServiceJavaBridge.getJobSteps(jobs, jobId);
    // Inspect the matching job and steps, not just the existence of a recommendation.
}
```

## Operator changes (not inspection)

These change kernel state. Run one only after the operator has chosen it from the evidence above. `JobsServiceJavaBridge.stop(jobs, jobId)`, `resume(jobs, jobId)` and `delete(jobs, jobId)` stop, resume or delete one job in this store and namespace. The ID is a UUID string; anything else throws `IllegalArgumentException`. `getJob` returns null when the job is absent, which is not proof of completion.

## Not supported in this SDK

- **Observer registrations and live state:** no blocking read for identity/type/sequence, running state or transition time, last handled/next expected, count, live subscription, owner, subscribed types or replay policy. Use the scoped Workbench view; confirm subscription definitions with the owner if not shown. Do not substitute the sequence's next append position for observer progress.
- **Namespace-wide failures, resolution, partition quarantine and classified attempt kind:** the Java failure bridge reads one observer and does not supply these flags or a category. Use **Failed partitions** in Workbench; report unknown where unavailable rather than inferring a value from exception text. Leave retry, replay and job changes to the operator.
- **Append-completion wait:** none. Compare the tail and the observer's failed partitions as above, and its checkpoint in Workbench; never append again to obtain a result.
- **Removing an observer whose code is gone:** no blocking call. Use Workbench or an authorized operator tool; do not fast-forward as a substitute.

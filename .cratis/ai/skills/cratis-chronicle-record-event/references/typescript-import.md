# Import ordered historical events

Use `import` for an iterable or async iterable of historical events in one sequence. Positions are assigned anew. Supply known provenance; missing values are not taken from the importing process's ambient identity or correlation.

```ts
const result = await log.import([
    { eventSourceId: orderId, event: placed, occurred: originalDate, correlationId,
      causedBy: originalActor, sourceSequenceNumber: originalPosition }
], { onInvalid: OnInvalidEvent.Skip });
if (!result.isSuccess || result.rejectedCount) inspect(result.state, result.failureReason, result.rejections);
```

Entries also support `generation`, `subject`, `tags`, `namedTags` and the same per-entry free-form or declared route as a mixed batch. `OnInvalidEvent.Reject` is the default; choose `Skip` only if partial acceptance is intentional. Rejections carry `index`, `eventType`, `reasons`. Reconcile `eventsStaged`, `eventsCommitted`, `alreadyAppended`, `firstSequenceNumber` and `lastSequenceNumber` before marking a load complete.

```ts
const session = await log.beginImport(savedImportId, { onProgress: reportProgress });
await session.add(entriesAfterPrefix(session.eventsAcknowledged), signal);
const outcome = await session.complete(signal);
```

Save `session.importId` when starting without an ID. Reattach using that ID and the same ordered input; skip the acknowledged prefix. Alternatively consume `session.progress(signal)` asynchronously. To intentionally stop, `await session.abandon(signal)`; do not assume it undoes committed entries. `ImportOptions` also accepts `importId`, `signal`, `maxEventsPerChunk` (kernel cap applies), `maxChunksInFlight` (default four), `maxChunkAttempts` (default five) and `waitForCommit` (default true). When false, completion of submission is not completion of storage.

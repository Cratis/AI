# Effect boundaries in Java

## Append outcomes

Use the Chronicle JVM client's `BlockingEventSequence` in a blocking caller. Names in the example are illustrative.

```java
var result = sequence.append(slotId, new SlotReserved(reservationId));
```

- Check `isSuccess()`, `getConstraintViolations()`, `getConcurrencyViolation()` and `getErrors()` (`AppendError.getMessage()`). `appendMany` returns a list of results; check every result and avoid treating repeated batch-level violations as separate writes. Do not report success from `getSequenceNumberValue()` alone.
- Correct a schema or constraint rejection or redo a conflicting decision from fresh state. Treat `AppendOutcomeUnknown`, an unclassified infrastructure failure or an ambiguous exception as indeterminate; a lookup miss does not establish noncommit.

Not supported in this SDK: keyed appends, effect receipts, prepared-content verification and append-result observer waits — delegate required guarantees to the owning service or verify the particular observer effect separately. The append result does not expose the retry flag or concurrency-check-performed field. Do not blindly resend to compensate for a missing result. The shared request completion adapters are for ASP.NET Core; complete and inspect the write before responding from the JVM service.

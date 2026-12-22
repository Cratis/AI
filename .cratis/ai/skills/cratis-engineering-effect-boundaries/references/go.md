# Effect boundaries in Go

## Append outcomes

Use the destination sequence. Names in the example are illustrative.

```go
result, err := sequence.Append(ctx, slotID, SlotReserved{ReservationID: reservationID})
```

- Inspect both `err` and `result.Disposition`; even with a nil operation error, domain rejection is a `Rejected` result. `result.Err()` promotes result failures to errors. `Committed` is confirmation; `Unknown` or an `OutcomeUnknownError` means commitment may have happened. A lookup miss is not noncommit.
- Read `ConstraintViolations`, `ConcurrencyViolations` and `Errors`. `AppendBatch` returns one `BatchResult`; inspect `Positions` in input order only on commit, and `ConcurrencyCheckPerformed` for confirmation that every supplied scope ran. Position zero is a valid committed position, not a success flag.
- `ConstraintIndexUnavailable` alone is a named no-write refusal. For that confirmed refusal, retry unchanged after a delay with a bound; don't generalize it to mixed or other append errors.
- Use `AppendWithMetadata`, `AppendManyWithMetadata` or `AppendBatchWithMetadata` when you need `operation.WaitForCompletion(ctx, observers, timeout)`. First inspect the append via `operation.Result()`, then read `IsSuccess()`, `TimedOut()`, `Trivial()`, `FailedPartitions()` and `OutstandingObservers()` separately on the completion result.
- `PrepareBatch` freezes local content, metadata and scopes without I/O for `AppendPreparedBatch`. This is not deduplication; resending the snapshot after an unknown outcome can repeat the write.

Not supported in this SDK: keyed batch appends (for one event use `AppendOnce` from the first attempt; import keys are separate), effect receipts and stored-content verification — delegate those guarantees to the owning service when needed. Keep a direct unkeyed attempt indeterminate until reconciled. The shared request completion adapters are for ASP.NET Core; complete and inspect the write before sending the Go service response.

# Returned operations in Java

Arc's JVM command pipeline does not execute a returned Java object as a provider operation. Naming a record `SeatHold` or giving it an `execute` method does not register a callback. Names here are illustrative.

If holding a seat **must succeed before** the reservation commits, send one command to an operation-capable host that owns both the hold and the reservation decision. Do not hold the seat in Java and then ask the host to commit: its pipeline cannot compensate a call it did not start.

If the hold **may follow** commit, use the Chronicle integration to return a reservation-requested event from the command instead. Have an idempotent consumer request the hold using the reservation ID. The committed fact means “requested,” not “held”; record the provider outcome separately. See `cratis-chronicle-react-to-fact`.

## Not supported in this SDK

- **Operation declarations:** no singular or ordered batch declaration, operation dependency preflight, or combined operation/event/response return. A response-value handler can consume a returned value but does not enroll a reversible provider call.
- **Commit-aware compensation:** no operation failure context, reverse-order callbacks, shared cleanup timeout, or commit-disposition rules for provider recovery. Command execution scopes and Chronicle event handling do not supply these semantics. A `catch` in the handler cannot observe a later commit failure.
- **Operation diagnostics and testing:** no operation declaration checks, recovery summary, per-invocation outcomes, or operation pipeline assertions. Test pre-commit guarantees in the owning host; for post-commit delivery test the committed request and the consumer's behavior on duplicate delivery.
- **Modeled system abilities:** no operation-scoped ability invoker. If that contract is required, let the host that implements it invoke the ability.

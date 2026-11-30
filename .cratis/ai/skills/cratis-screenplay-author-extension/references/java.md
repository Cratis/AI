# Java extension backend

Not supported in this SDK: there is no Java extension SDK. The backend is a separate process on the same JVM toolchain, so write it in Kotlin; implement the protocol in Java only when Kotlin is ruled out (see [the protocol without an SDK](protocol.md); verify webhook signatures with `javax.crypto.Mac` `HmacSHA256` and `MessageDigest.isEqual`).

## Kotlin backend

- `cratis extension new --backend kotlin` scaffolds a Gradle backend; the contract declares `backend runtime jvm <version> assembly "backend/<Name>.jar"`.
- Artifact `io.cratis.stage:stage-extensions`, package `io.cratis.stage.extensions`. It is not in a Maven repository: the scaffold's scripts include a local clone of the Stage repository as a Gradle composite build, named by `CRATIS_STAGE_SDK`.
- Builder: `Extension.create(name, version)`, then `.ability(name, EffectClass.Safe|Idempotent|Once, outcomes, contractMajor) { call -> outcome }`, `.trigger(name)`, `.setting(name, required)`, `.secret(name, required)`, `.http(prefix) { call -> HttpReply(status, body, headers) }`, and `.listen(port, host).start()` then `.awaitTermination()`.
- Handlers are `suspend` functions, so keep them in Kotlin. `call` has `tenant`, `system`, `invocationId`, `idempotencyKey`, `attempt`, `deadline`, `causation`, `traceparent`, `input` (JSON) and `host`.
- Outcomes: `AbilityOutcome.Returned(output, outcome)`, `Accepted`, `NotSent(reason)`, `Failed(reason, effectRuledOut)`. A thrown exception becomes failed with the effect not ruled out.
- `call.host` (`suspend`): `setting(name)` / `secret(name)` → `String?`; `trigger(trigger, payloadJson, deduplicationKey)`; `answer(outlet, payloadJson, invocationId)`; `log(Level, message, attributes)`; `counter(name, value, attributes)`; `histogram(name, value, unit, attributes)`. Host errors throw `HostServiceException`.
- Not supported in the Kotlin SDK: a correlation key on `trigger` (so a raise resumes no waiting workflow run), a webhook signature helper, and the delivery identity on `HttpCall` (deduplicate on the provider's event id).

Frontend components are always TypeScript (see Frontend components in the skill).

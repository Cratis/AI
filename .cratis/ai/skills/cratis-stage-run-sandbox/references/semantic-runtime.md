# Understand semantic sandbox execution

## Code bodies

Named rules, command and concept validations and reducer transitions can run in an isolated body worker. A timeout, memory breach or worker failure (`STAGE-IMPL-007`/`008`/`009`) is unsupported execution, not a validation rejection. Code-bodied handlers, policies, reactions and query performers can leave the session ready with warnings but refuse operations that reach them (`STAGE-IMPL-003`).

## Protected command reads

- `command reads protected` - opt in once at the model root when a command decides against another view. Each command `reads` declaration looks up one keyed view, using the named `by` command property or the command's identifier. After authorization and property/concept validation, a missing required view rejects before requirements or generation; `/validate` also reports that absence. Use a declared read's single-level property in a `require` condition or an event mapping, not in `produces when`, responses or routing.
- Protected requirements with non-Error severity are refused (`STAGE-ESM-045`), including on reaction-invoked commands. EventModel and the structural runner refuse protected command reads (`STAGE-ESM-044`); changing engines cannot make these reads safe.
- Before committing, Stage incorporates outside facts through the observed log tail. A later fact matching the protected read's key and event contracts causes a concurrency violation rather than a stale write. Unrelated facts can affect commit-time constraints and projections but do not trigger reaction settlement again. The complete batch is tail-guarded, even if empty. After a definite tail-guard rejection Stage can retry the decision with the same generated values only if settlement invoked no commands; repeated tail movement returns a conflict. An unknown write outcome faults the session, never retries or reports success.
- Semantic queries and conventional snapshot queries refresh from Chronicle through the observed tail. An unreadable suffix faults the session; `ready` is not a promise of continuous synchronization. Live subscriptions see outside appends after an operation refreshes the world, not through background polling.

## Dates and assertions

- Date and DateTime ordering and equality in requirements, conditional productions and validation rules compare calendar days and UTC instants respectively, including concept-backed values. A participating DateTime input needs an explicit offset or `Z`; Stage checks this after authorization and before ordinary input validation.
- DateTime event and view assertions in specifications instead compare canonical round-trip text ordinally: zero offsets normalize to `Z`, but different non-zero offsets remain distinct even at the same instant. Match the expected offset, or exercise the instant comparison as a command rule. Journey string assertions are ordinal comparisons of the returned JSON, not instant comparisons either.

## Sensitive values and erasure

- The semantic host marks personal-data and secret concept values on event fields for Chronicle encryption at rest and release on read. Use `pii` for personal data and `secret` for confidential nonpersonal values; a concept marked `pii secret` uses PII protection only. Encryption at rest is not redaction from an authorized read or a reason to use real sensitive data in a sandbox.
- Chronicle erases personal data by destroying the key for the event source; encrypted facts remain in the immutable log. The sandbox does not resolve separate subject lineage. Secret-only fields do not participate in personal-data erasure. Do not infer that erasure removes other copies or values already released into the session.

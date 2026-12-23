# Understand semantic sandbox execution

## Code bodies

Named rules, command and concept validations and reducer transitions can run in an isolated body worker. A timeout, memory breach or worker failure (`STAGE-IMPL-007`/`008`/`009`) is unsupported execution, not a validation rejection. Policies, reactions and query performers with code bodies can leave the session ready with warnings but refuse operations that reach them (`STAGE-IMPL-003`).

C# command handler bodies, inline or from a file, run after authorization and validation when every `produces` is unconditional. Described handlers, other languages and `may produce` are listed as unsupported without blocking the rest of the model: authorization and validation still run, and a request that reaches the handler is refused with nothing appended (`STAGE-IMPL-002` in the specification executor); conditional productions beside a handler are refused too. Keep the body pure, because one request can run it more than once. A body that fails or returns a malformed payload appends nothing.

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

## State machines, workflows and durable grain state

Stage runs state machines, workflows and the ability-invocation ledger on its own Orleans silo, beside the Chronicle kernel. These are Stage settings, passed like the others (`--stage-setting`, or `Stage__…` on a directly started container).

- By default grain state is in memory: nothing the silo holds survives the container, and a `once` ability is refused unless `Invocations:AllowVolatileOnce=true`.
- `Orleans:Storage=MongoDB` with `Orleans:ConnectionString` and `Orleans:DatabaseName` keeps grain state across restarts; `once` abilities then run without the volatile override.
- `Orleans:SiloPort` (default 21111) and `Orleans:GatewayPort` (default 31000) move the silo when something else in the container needs those ports. The kernel keeps the Orleans default ports.
- Instead of repeating settings on every start, mount a `cratis-stage.json` file and name its path in the `STAGE_CONFIG` environment variable of a directly started container. It holds the same keys under a `Stage` object and is reloaded on change.

## Known limits

- **Caller identifier in policies.** In an older Stage, a policy that compares with `$identity.id` denies every persona, because the sandbox evaluates it without the caller's identifier. A newer Stage supplies `persona:<name>` for a persona; only a query whose policy reads recorded state still always denies. When every persona is denied, prove the policy with `screenplay specs`, report the slice as not tried in the sandbox, and do not loosen the policy to get a result.
- **Repeated live reads.** Do not poll an observable query with `?waitForFirstResult=true`. In an older Stage, repeated reads can fault the session: every later query answers 501 until a restart, and the restart discards the recorded facts. A newer Stage refuses only the failed request. `cratis run` starts the Stage version its CLI release names, which can be older than the latest Stage release; `docker ps` shows the running image.

## Reviewer feedback in a sandbox

Off unless the host configuration asks for it. Without it there are no feedback routes, no `/stage/model-references` and no feedback button.

| Setting | Meaning |
| --- | --- |
| `Stage:Sandbox:Notes:Enabled` | `true` hosts the feedback (Notes) backend in the sandbox. |
| `Notes:ApplicationName`, `Notes:PublicationId` | Required. What the receiving side sees on every note. Name the staged session, not a published release. |
| `Notes:Transport` | `SameKernel` (default): the receiving side reads this kernel's outbox. `Http`: the sandbox sends notes to a collector; then `Notes:CollectorUrl` and `Notes:CollectorTokenFile` (or `Notes:CollectorToken`) are required. A sandbox that runs its own kernel shares none with the receiving side: use `Http`. |
| `Notes:CollectorTenantId` | `Http` only, optional. The tenant the collector knows this publication by. Unset, each note names the namespace it was given in, and the collector refuses a note that names another tenant than its publication's. Set it unless that namespace has the tenant's name. |
| `Stage:Sandbox:Notes:ModelReferencesFile` | Optional JSON file mapping `module:`, `feature:`, `slice:` or `screen:` plus the qualified name to the identifier the source model gave that element. A key the model does not have is refused. Without it, notes name the element but carry no identifier. |
| `Notes:AccessMode` | `Everyone` (default): every signed-in user may give feedback. `GrantedUsers`: only users the receiving side granted the right. See below. |

The host refuses to start, naming what is missing, when the options are incomplete.

### Limit who may give feedback

Prefer `Notes:AccessMode=GrantedUsers` when only invited reviewers should give feedback. Do not widen to `Everyone` because the sandbox uses `Http`: both transports carry grants.

| Transport | Where grants come from | Also set |
| --- | --- | --- |
| `SameKernel` | The granting application's decisions, read from its event store on the shared kernel (`Direct` unless the host is built with another) | Nothing more |
| `Http` | The collector, which the sandbox asks for the granted users of its publication | Optional `Notes:AccessRefreshInterval` (default `00:00:30`) and `Notes:AccessMaxStaleness` (default `00:05:00`; the host refuses to start when it is shorter than the interval) |

Over `Http` the list is polled and it **fails closed**:

- Until the first list arrives nobody may give feedback, so a reviewer can be refused for a moment after start.
- When a refresh fails, the last list stands for `AccessMaxStaleness` after the collector last confirmed it. After that nobody is granted until a refresh succeeds. The host keeps running and logs a warning.
- A revocation takes effect at the next poll, not immediately.

A user who is not granted sees no feedback button, and a note is refused with `Giving feedback is not available to you.` Users keep seeing and withdrawing their own earlier notes.

Verify the restriction before relying on it: sign in as a user nobody granted and confirm there is no feedback button. If the button shows, this host does not apply the access mode and every signed-in user can give feedback. Then limit who can reach the sandbox and who holds the collector token, and report the gap; do not present the sandbox as restricted.

With `Everyone`, the only bounds are who can sign in to the sandbox and, over `Http`, who holds the collector token.

# Architecture

`Cratis.AI` is a single packable project (`Source/Cratis.AI/`), organized into vertical-slice
folders in the house style both donor repositories (Direct, Studio) already follow. Specs live
inline (`for_*/when_*/given/`) in a sibling `Cratis.AI.Specs` project, kept out of the published
package (`IsPackable=false`).

## Layers, in dependency order

```text
Abstractions/    the seams a consumer implements - never references Direct.* or Studio.*
Common/          cross-cutting concepts and helpers (WeekKey, MonthKey, ModelName, command-pipeline helpers)
Harnesses/       the CLI harness a job session runs under (Harness: Claude, Pi, Copilot)
Agents/          agent identity, causation, and the IAgentExecution scope
LanguageModels/  the single-shot completion contract (ILanguageModel, IVisionLanguageModel for image input, LanguageModelResult, ManagedLanguageModel)
Images/          image generation and editing (IImageModel, image bytes and media types, ManagedImageModel)
Providers/       provider vocabulary, vendor clients, pools, tiers, resolution
Usage/           the usage subsystem: concepts, the event, the command, the read models
Decisions/       bounded decisions (IDecisions): context in, a probability distribution over the caller's choices out
Workers/         worker/harness scheduling contract (IWorkerRuntime) and its Docker and Kubernetes runtimes
Conversations/   the conversational API: IAIChatClients hands out pooled IChatClients (multi-turn, streaming, tool calls)
Configuration/   AddCratisAI() and the builder consumers configure seams through
```

Each layer only depends on the ones above it in this list. `Abstractions/` has no dependency on
anything else in the package; `Harnesses/` has none either, and `Agents/`, `Providers/` and
`Usage/` name a session's harness through it. `Decisions/` builds on `Common/` and records its own
usage through `Usage/`. `Conversations/` depends on `Providers/` for
resolution the same way `LanguageModels/` does.

### Conversations

`IAIChatClients.For(purpose)` returns a Microsoft.Extensions.AI `IChatClient` whose provider is
resolved per call from the agent behind the purpose: an explicit provider is used directly, and a
pool ranks its members and tries them best first. A member that failed a real call recently ranks last;
then a member with no headroom or exhausted capacity ranks after the rest; then the most headroom in
the vendor-reported usage windows wins, then known remaining capacity, then the fewest tokens burnt over
the trailing week, with job count and declaration order as tie-breakers
(`PoolMemberSelector`). `For(purpose, ChatAgentTarget)` does the same for an agent
the caller defines. Each call goes through the provider concurrency gate, a 429 parks the provider
through the rate-limit cooldown, and tokens spent are recorded as agent usage.

Failover has boundaries. A streaming call can move to another pool member only until its first update
arrives; after that a failure is surfaced to the caller. A Claude Code turn also stops failing over
once the caller's function invocation has been attempted, even if the tool failed, because its effects
may already have happened. The package does not replay arbitrary effects.

For other providers, the pool sees one model request at a time. When you wrap the client with
`UseFunctionInvocation()`, the tool loop runs outside the pool: each model request in the loop is
dispatched on its own, and a failover resends that request's messages, including earlier tool results,
to another member. The tools themselves are executed by the caller's loop, not by the pool, so the
pool never re-runs one. The pool does not track whether tools ran earlier in the conversation; only
Claude Code reports a tool attempt inside a turn, so only it carries that stop. See
[`provider-capacity.md`](./provider-capacity.md) for how pools rank and skip members.

This describes the package. It does not say every consumer has moved its conversations onto it;
[`migration-status.md`](./migration-status.md) records what remains.

## Why Abstractions comes first

Plan Section 5.1: "Create `Source/Cratis.AI/Abstractions/` first - nothing else can move cleanly
until these exist." The package never references a consumer's domain types (`Direct.Agents`,
`Studio.Settings.AI`, ...) - every place the original donor code reached into Direct's or Studio's
own domain is instead a seam:

| Seam | Answers | Consumer supplies |
|---|---|---|
| `IAIAgents` | Who is this agent? | A lookup over the consumer's own agent catalog |
| `IAIAlerts` | Who gets told when something operational goes wrong? | The consumer's alerting system, or the shipped no-op default |
| `IAIUsageAttribution` | What does this session's usage belong to, in the consumer's own domain? | The consumer's own resolution (Direct: issues a session covered) |

See [`abstractions.md`](./abstractions.md) for the full contract and how a consumer wires them up.

## Identity and causation

Every event an agent-driven code path causes must be attributed to the agent, not to an
undifferentiated system identity - and the causation chain leading to it should say *why* the agent
was acting (which purpose, which session), not only *who*. Chronicle already ships two separate
mechanisms for this (`Cratis.Chronicle.Identities.IIdentityProvider` and
`Cratis.Chronicle.Auditing.ICausationManager`); `Agents/IAgentExecution` is the one call that opens
both together, so a call site cannot establish one and forget the other. See decision
[`0001-agent-identity-and-causation.md`](./decisions/0001-agent-identity-and-causation.md) for the
full reasoning, including why authorization is deliberately left out of the package's own
`IAgentExecution` and stays a consumer concern.

## Usage

Every operation the package performs - a single completion, a conversation turn, a harness-run
worker session - is meant to return a result carrying its usage (tokens, cost, duration, and for
harness sessions, CPU and memory), and to append one `AgentSessionUsageRecorded` event through the
Chronicle client. See [`usage.md`](./usage.md).

## Type discovery: why the assembly must be named `Cratis.AI`

Chronicle's `DefaultClientArtifactsProvider` discovers package-referenced assemblies by reflecting
over ones whose name starts with `Cratis`. `Cratis.AI.csproj` pins `AssemblyName` explicitly for
this reason - renaming it silently breaks event-type/read-model/reactor discovery for every consumer.
Arc's own generated type-discovery path has a second, independent ordering hazard: `AddCratisAI()`
must be called before `AddCratisArc()`/`AddChronicle()`, or a lazily-loaded `Cratis.AI.dll`
contributes nothing to the type universe Arc snapshots. `AddCratisAI()` self-checks this at startup
and throws a `CratisAIOrderingViolation` naming the fix rather than failing silently - see
[`abstractions.md`](./abstractions.md#registration-and-the-ordering-rule).

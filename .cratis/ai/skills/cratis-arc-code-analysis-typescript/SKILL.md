---
name: cratis-arc-code-analysis-typescript
description: Use when adding Arc's static lint to a Node Arc server project, choosing its preset or options, or fixing an `arc-core/*` finding such as missing-field, ARC0004 or ARCCHR0006. Not for errors the Arc builder throws at startup (use cratis-arc-host-application) or C# Arc analyzer diagnostics (use cratis-code-review).
license: MIT
---

# Lint Arc server artifacts before startup

## Contents

- What it is
- When to use it
- How it behaves
- Default path
- Capability catalog
- Pitfalls
- Route near misses

## What it is

Arc's server lint plugin reads command, read-model, validator and reactor declarations and reports binding, discovery, authorization and Chronicle mistakes while code is edited, before the builder validates the graph at startup or a request fails on the wire. Every finding is named `arc-core/<rule>`; a rule keeps a .NET `ARC`/`ARCCHR` ID only where the same mistake exists on a Node server. This skill covers only that plugin for the Node Arc server; C# Arc analyzer diagnostics belong to `cratis-code-review`.

Read `references/<language>.md` for the project's SDK (`.csproj` → csharp, Node server `package.json` → typescript, `*.kt` → kotlin, `*.java` → java, `go.mod` → go, `mix.exs` → elixir); only the project's languages are installed.

## When to use it

- Use it on every Node Arc server project, in the editor and in CI: it catches mistakes that otherwise appear only at startup or as silently missing data (unmarked fields, undiscovered artifacts, discarded values).
- It complements, never replaces, runtime checks. Decorators that throw when misapplied, the builder's startup validation (missing services, lifetimes, parameter binding, stale generated metadata) and the proxy generator's metadata check stay authoritative; a clean lint is not proof that the server starts.
- Its rules look only for Arc server declarations, but the presets apply to every TypeScript file: generated proxies and the generated metadata module are parsed and linted unless the project ignores them.

## How it behaves

- **Recognition is by import.** A rule sees an artifact only when its Arc decorators are imported directly from the Arc core package, field markers from Fundamentals, and Chronicle markers from the Chronicle client package or its `reactors`, `events` or `compliance` entry points (aliases and namespace imports count). Wrapper decorators and local re-export modules are invisible, so such artifacts get no findings.
- **Two presets, both strict.** Each enables its rules as errors on all `.ts` and `.tsx` files. Neither sets a parser or ignores anything: the project supplies the TypeScript parser and its own ignores.
- **Type information widens coverage.** Without it, ARC0003 and ARC0015 report nothing and the binding rules compare counts only, without saying so.
- **Rules are bounded static analysis.** Each recognizes specific shapes (stated per rule in the language reference); a clean run is not proof of correctness, especially for the Chronicle rules.
- **No automatic fixes.** The right fix depends on intent (wire contract, intended access, replay behavior), so apply it by hand.

## Default path

1. Install the plugin with its peer tooling and add the type-checked preset after the TypeScript-ESLint recommended configuration in the server's flat config (see Setup in your language reference).
2. Add an explicit ignore for generated output: the proxy output directory and the generated metadata module. No preset excludes them.
3. Make every linted file part of a TypeScript project, or ignore it: the type-checked preset uses the project service and fails on files that no project configuration covers.
4. Run the linter over the server source in CI beside the type check and specs. When the project generates artifact metadata, also append the metadata check flag to its existing metadata-generation command in CI (`cratis-arc-generate-proxies` owns that setup); otherwise stale metadata surfaces only when the host registers it at startup.
5. Done when the run reports no `arc-core/*` finding, and a deliberately broken artifact (a command property without a field marker) fails with `arc-core/missing-field`.

Choose the untyped `recommended` preset only when the linted files cannot get TypeScript project information, and accept losing the type-dependent checks.

## Capability catalog

Exact triggers, boundaries and fixes for each rule: see Fix a finding in your language reference. Options and opt-in rules: see Options in your language reference.

**Presets and options**

- `recommended-type-checked` (default): every rule except the opt-in name rule, with project-service type information; the only preset that runs ARCCHR0006, ARCCHR0010 and ARCCHR0041.
- `recommended`: the same rules minus ARCCHR0006, ARCCHR0010 and ARCCHR0041, with all type comparisons skipped; use only without type information.
- `query-argument-name` (opt-in, in neither preset): requires each query wire argument name to equal its local parameter name; enable when the team adopts that convention, and satisfy it by renaming the local parameter, never the wire name.
- `validator-target` option `generatedMetadata`: accepts validators without an explicit target; enable only for files whose host installs generated metadata that CI checks.

**Model binding and discovery**

- `missing-field`: a non-private command or read-model property without a field marker; the wire schema omits it.
- `declared-field`: a field marker on a declare-only property, which the emitted class does not contain.
- `inject-binding`: a command handler's injection tokens disagree in count or provable type with its parameters (one extra leading parameter may take the prepared value).
- `query-binding`: explicit query descriptors disagree in count with the parameters before the first default or rest parameter, or in provable type.
- `misplaced-decorator`: query, injection or method-level authorization markers on a member where Arc ignores or rejects them.
- `unexported-artifact`: a command, read model or validator that is not exported, so discovery never registers it.
- `validator-target`: a validator subclass without an explicit target, which Arc never registers.

**Commands, queries and authorization**

- `arc0002`: a class shaped like a command (public instance fields and an instance handler) that is not marked as one.
- `arc0003` (type information): a separate class handling a command; Arc runs only the command's own handler.
- `arc0004`: a command with no instance handler, own or inherited.
- `arc0005`: a preparation step returning a value that the handler has no parameter for.
- `arc0010`: an async command handler with no asynchronous work.
- `arc0012`: a built-in error thrown from a command, validator or read model.
- `arc0014`: a query method with type parameters, which an HTTP caller cannot supply.
- `arc0015` (type information): a query converting a primitive parameter into a concept inside its body, which skips concept validation.
- `arc0019`: anonymous access combined with sign-in or roles on one declaration.

**Chronicle integration**

- `arcchr0003`: a reactor appending directly to a store it obtained instead of returning the event.
- `arcchr0006` (type-checked preset): a reactor returning a command with no replay decision for that event.
- `arcchr0007`: a command's handler or preparation step appending directly instead of returning events.
- `arcchr0009`: a command field whose name reads as a secret and would be written to the causation of every appended event.
- `arcchr0010` (type-checked preset): a keyless command returning a plain Guid beside an event, so the Guid does not select the event source; return it as the event-source response or give the command a key.
- `arcchr0041` (type-checked preset, warning): a write through the MongoDB collection of a read model that a Chronicle projection or reducer builds; append an event instead.

**Not mapped:** the .NET IDs without a Node counterpart, and why, are listed under Fix a finding in your language reference.

## Pitfalls

- A suppression hides the finding, not the failure: `missing-field`, `unexported-artifact` and `validator-target` describe data or artifacts that the runtime drops without an error.
- Renaming a query's wire argument to satisfy a naming rule changes the HTTP contract and every generated proxy; rename the local parameter.
- Resolving ARC0019 by deleting the restriction can expose a protected operation. Keep the intended access.
- For ARCCHR0006, once-only skips the effect during replay but does not stop redelivery after recovery, so the command must stay safe to run twice. Skip replay only for effects that must not repeat; otherwise add a replay handler for the same event.
- ARCCHR0009 is a name heuristic over a fixed word list. Names containing password, secret, token, credential or apiKey are withheld at runtime and never reported; any other secret is recorded unless marked. Mark an operational secret field not-audited and personal data PII, never one for the other.

## Route near misses

- Declaring the artifacts the rules check: `cratis-arc-declare-command`, `cratis-arc-expose-query`, `cratis-arc-validation-typescript`, `cratis-arc-authorize-request`.
- Errors thrown when the builder starts or registers generated metadata: `cratis-arc-host-application`; generating and checking that metadata: `cratis-arc-generate-proxies`.
- Replay-safe reactor effects: `cratis-chronicle-react-to-fact`. Personal data in events and read models: `cratis-chronicle-protect-personal-data`.
- C# Arc analyzer diagnostics: `cratis-code-review`.

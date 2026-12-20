# Lint a Node Arc server with `@cratis/eslint-plugin-arc-core`

## Contents

- Setup
- Run it in CI
- Options
- What the rules recognize
- Fix a finding
- When the plugin does not load or rules never fire

Paths and class names below are illustrative.

## Setup

Install the plugin and its peer tooling in the server project. `typescript-eslint` supplies the TypeScript parser; `typescript` must already be installed:

```sh
npm install --save-dev @cratis/eslint-plugin-arc-core eslint typescript-eslint
```

Add the type-checked preset after the TypeScript-ESLint recommended configuration in the flat config, with an explicit ignore for generated output, because neither preset ignores anything:

```javascript
// eslint.config.mjs
import arc from '@cratis/eslint-plugin-arc-core';
import tseslint from 'typescript-eslint';

export default tseslint.config(
    { ignores: ['Web/src/generated/**', 'Features/generatedMetadata.ts'] },
    ...tseslint.configs.recommended,
    arc.configs['recommended-type-checked']
);
```

A configuration object containing only `ignores` excludes those paths from every rule. List the proxy output directory and the generated metadata module that the project actually uses.

The type-checked preset turns on `parserOptions.projectService`. A linted file that no `tsconfig.json` includes fails to parse: add it to a project, or ignore it. Replace the preset with `arc.configs.recommended` only when the files cannot get type information; it drops `arcchr0006`, `arcchr0010` and `arcchr0041`, and `arc0003` and `arc0015` then report nothing.

## Run it in CI

```sh
npx eslint src
```

Substitute the server source directory. Run it beside `tsc` and the specs. Every enabled rule reports as an error, so any finding fails the step.

When the project generates artifact metadata, append `--check-metadata` to the existing `arc-proxygenerator --project … --metadata <file>` command in CI. The check needs `--metadata`, cannot be combined with `--watch`, writes nothing and reports that the generated artifact metadata is current. Without it, stale metadata fails only at startup, when `builder.useGeneratedMetadata(metadata)` rejects it. `cratis-arc-generate-proxies` owns the generation command itself.

## Options

**Matching query argument names (opt-in).** Arc binds query descriptors to method parameters by position, so a wire name may differ from the local name:

```typescript
@query(argument('shiftId', ShiftId))
static byShift(id: ShiftId) { /* the wire argument shiftId arrives as id */ }
```

Enable `query-argument-name` when the team wants wire and local names to match:

```javascript
{ rules: { 'arc-core/query-argument-name': 'warn' } }
```

To fix its finding, rename the local parameter (`id` → `shiftId`). Renaming the wire argument changes the query string that callers and generated proxies send.

**Validators registered by generated metadata.** With generated metadata, Arc reads a validator's generic target from source, so `@validator(Target)` is optional. Scope the option to the files compiled with that metadata:

```javascript
{ files: ['Features/**/*.ts'], rules: { 'arc-core/validator-target': ['error', { generatedMetadata: true }] } }
```

The option only silences the finding; it does not register the validator. Enable it only when the host calls `builder.useGeneratedMetadata(metadata)` before `discover()` or `add()` and CI runs `--check-metadata`; otherwise the validator may never register. Verify that invalid input is rejected.

## What the rules recognize

Each decorator must be imported directly from its package; aliases (`import { command as cmd }`) and namespace imports (`arc.command()`) count, but wrapper decorators and local re-export modules do not:

| Marker | Package |
| --- | --- |
| `@command`, `@readModel`, `@query`, `argument`, `service`, `@inject`, `provided`, `@validator`, `@authorize`, `@roles`, `@allowAnonymous`, `@key`, `tuple`, validator bases | `@cratis/arc.core` |
| `@field` | `@cratis/fundamentals` |
| `@notAudited`, `eventSourceIdResponse` | `@cratis/arc.chronicle` |
| `@reactor`, `@onceOnly`, `@replay` | `@cratis/chronicle` or `@cratis/chronicle/reactors` |
| `@eventType` | `@cratis/chronicle` or `@cratis/chronicle/events` |
| `@pii` | `@cratis/chronicle` or `@cratis/chronicle/compliance` |

`arcchr0009` additionally runs only when `@cratis/arc.chronicle` resolves from the linted file.

## Fix a finding

Read [Rule fixes](typescript-rule-fixes.md) for each rule's exact trigger, what it cannot see, and the fix that preserves behavior.

## When the plugin does not load or rules never fire

- Compare the installed plugin's `peerDependencies` (`eslint`, `@typescript-eslint/parser`, `typescript`) with the installed packages, and install any that are missing or outside the range.
- Confirm that the flat config applies the TypeScript parser to the linted files (the `tseslint.configs.recommended` entry does); without it the rules cannot read decorators.
- If a known mistake produces no finding, check that the decorator is imported directly from the package in the table, not through a wrapper or a local barrel file.
- If only type-dependent rules stay silent, confirm the type-checked preset is active and the file belongs to a TypeScript project.

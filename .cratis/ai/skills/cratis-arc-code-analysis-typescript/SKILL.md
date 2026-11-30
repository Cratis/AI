---
name: cratis-arc-code-analysis-typescript
description: Use when adding the Arc ESLint plugin to a Node.js server project or fixing an arc-core lint finding such as missing-field, ARC0004 or ARCCHR0006. Not for configuring server artifact bindings (use cratis-arc-declare-command).
license: MIT
---

# Lint Arc server artifacts with `@cratis/eslint-plugin-arc-core`

The plugin finds model-bound binding mistakes in `@command()`, `@readModel()`
and validator classes before `build()` or the first request. It targets ESLint
10 flat config and `typescript-eslint`. It is for Node server artifacts, not the Arc frontend. Install the plugin and tooling in the server project:

```sh
npm install --save-dev @cratis/eslint-plugin-arc-core eslint@10 typescript-eslint
```

```javascript
// eslint.config.mjs
import arc from '@cratis/eslint-plugin-arc-core';
import tseslint from 'typescript-eslint';

export default tseslint.config(
    ...tseslint.configs.recommended,
    arc.configs['recommended-type-checked']
);
```

Run `npx eslint src`, substituting the server source directory. Use the type-checked preset by default. Choose `recommended` when the files cannot use TypeScript project information. Either preset applies to `**/*.ts` and `**/*.tsx` under the `arc-core/` rule prefix. Exclude generated files and any files outside the TypeScript project when using the type-checked preset, or add the handwritten files to the project.

| Preset | Needs type information | Rules |
| --- | --- | --- |
| `recommended` | no | every rule except `query-argument-name`, `arcchr0006` and `arcchr0010`; type-dependent comparisons are skipped |
| `recommended-type-checked` | yes (`projectService`) | `recommended` plus `arcchr0006` and `arcchr0010` |

`arc-core/query-argument-name` is opt-in in both presets.

Read the [rule catalog](references/rule-fixes.md) when ESLint reports an `arc-core/*` finding.

## Pitfalls

- A suppression comment hides the finding, not the bug: `unexported-artifact`
  and `missing-field` describe things `build()` or the wire schema will break on.
- Arc decorators must come from `@cratis/arc.core`, and `@field` from `@cratis/fundamentals`; wrapper decorators are not recognized.
- The Chronicle rules need the decorator imports to come from
  `@cratis/chronicle` or `@cratis/chronicle/reactors`; the rule cannot prove a
  `this.client` field belongs to the reactor, so a non-match is not a clean bill.
- Lint complements, not replaces, `build()`: the builder validates the whole
  graph (missing services, lifetime mismatches, misplaced decorators, stale
  metadata) and `arc-proxygenerator --check-metadata` catches stale generated
  metadata in CI.

## Verify

Run `npx eslint src` with the type-checked preset in CI next to `tsc` and the
specs. A pass shows no `arc-core/*` findings; a deliberately broken artifact
(for example a `@command()` property without `@field`) should fail with
`arc-core/missing-field`.

## Route near misses

- Writing the artifacts: [declare the command](../cratis-arc-declare-command/references/typescript.md), [cratis-arc-expose-query](../cratis-arc-expose-query/references/typescript.md) and [cratis-arc-validation-typescript](../cratis-arc-validation-typescript/SKILL.md).
- The Roslyn analyzers for C# Arc: the C# command skills.

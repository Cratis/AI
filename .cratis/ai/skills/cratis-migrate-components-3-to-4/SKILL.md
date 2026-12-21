---
name: cratis-migrate-components-3-to-4
description: Use when upgrading a TypeScript application from Cratis Components 3 to Cratis Components 4, including a frontend that no longer compiles or renders unstyled after raising `@cratis/components` (component namespaces missing from the package root, `styledMode` or `CratisPreset` gone, PrimeReact selectors and `pt` keys that match nothing), and running the `@cratis/components.migrator` codemods in order. Not for other Components majors, new applications (`cratis-platform-start-application`), replacing the application's own PrimeReact controls (`cratis-components-choose-control`) or the general upgrade loop of versions, order and deployment (`cratis-platform-upgrade-application`).
---

# Move a TypeScript application from Components 3 to Components 4

Temporary guidance for one upgrade. Reinstall the AI corpus without this profile once the upgrade is merged. Run it inside the loop of `cratis-platform-upgrade-application`, which owns version pairing and the order across products. Paths and names in examples are illustrative.

## What changed

Components 3 rendered through PrimeReact 11. Components 4 renders its own markup, with no PrimeReact, PrimeIcons or Prime theme dependency. Imports, provider configuration, CSS selectors and some callbacks change, so this is not a version bump.

| Symptom | Cause | Who is affected |
| --- | --- | --- |
| `@cratis/components` has no exported member `Canvas`, `Common`, `DataTables` or another component namespace | The package root is setup-only: provider, configuration, message and icon types. Every component comes from its own subpath | Applications that import a namespace from the package root, as `import { Canvas } from '@cratis/components'` |
| `@cratis/components/styled`, `@cratis/components/compatibility` or `@cratis/components/primereact-v10-palette` cannot be resolved; `styledMode`, `CratisPreset` or `primeReactStyles` is missing | The renderer subpaths and their symbols are removed, with no replacement package | Applications that configured a PrimeReact preset or used the pass-through compatibility contract |
| Type error on `license`, `theme`, `defaults`, `pt`, `ripple`, `unstyled` or a z-index setting in the `value` of `CratisComponentsProvider` | The provider configures locale, messages, icons, routing and dialog header actions, not a renderer | Applications that passed renderer settings to the provider |
| Components render without the product's look; selectors on PrimeReact markup (`.p-*` classes, `data-scope` and `data-part` attributes) match nothing; a `pt` key is rejected | Components owns the markup. Parts carry `data-cratis-part`; `pt` takes the component's own parts, with plain HTML attributes as values | Applications with their own CSS or `pt` configuration for Components |
| A `Dropdown` `onChange` handler reads `event.value` and gets nothing, or fails type checking | `onChange` receives the selected value itself, not an event object | Applications with such handlers |
| `RadioButtonField` fails type checking for a missing `name` | Options bound to one property must share an explicit `name` | Applications with `RadioButtonField` |
| An import from the `Canvas` or `PivotViewer` subpath cannot resolve `pixi.js`, or the install reports it as a missing peer | `pixi.js` is an optional peer, no longer a dependency of the package | Applications that use `Canvas` or `PivotViewer` |
| `PivotViewerOptimized`, `CommandStepperContent` or an internal helper of `Canvas` or `Filter` is missing | Exports that were never a contract are removed | Applications that imported them |
| The install no longer brings `primeicons` | A string icon is still rendered as a class on an `<i>` element, but `primeicons` is no longer a peer of Components | Applications that pass PrimeIcons class strings |
| Dates in `DatePickerInput` follow `formatLocale` when set and ignore `dateFormat`; `clientFiltering` on a query table changes nothing | Both props are still accepted and do nothing. Without `serverQuery`, table filtering applies only to the loaded page | Applications that set them |

Not a break in Components 4, and still worth doing now: the `Button` props `text`, `link`, `outlined`, `rounded` and `severity` are deprecated and still work. A codemod moves them to `variant`, `tone` and `shape`.

An application that imports every component from a subpath, configures no PrimeReact preset, and has no CSS, `pt` configuration or handler from the rows above has nothing to change here beyond the version raise.

## Inventory before the bump

Search the frontend source. Each list is done when it is written down, even if it is empty.

1. The version of `@cratis/components`, `@cratis/arc`, `@cratis/arc.react`, `pixi.js` and every PrimeReact, `@primereact/*`, `@primeuix/*` and `primeicons` package in `package.json`. Components 3 is required as the starting point: the codemods accept an installed Components 3 or 4 and refuse anything else.
2. Every import from `@cratis/components` (the package root) and from the three removed subpaths.
3. Every `CratisComponentsProvider` and the keys of its `value`.
4. Every `pt` and `ptOptions` prop on a Cratis component, and every stylesheet rule with a `.p-*` selector or a `data-scope` or `data-part` attribute.
5. Every direct import from a PrimeReact package. These imports are the application's own and stay until they are replaced (step 7).
6. Every `onChange` on `Dropdown`.
7. Every use of `Canvas`, `PivotViewer`, `AutoCommandForm`, `RadioButtonField`, a PrimeIcons class string, `dateFormat` and `clientFiltering`.

## Order

Work on a branch. A checkpoint is source, package manifest and lockfile together. Save one only when the application's lint, type check, specs and production build pass. Steps 3 to 6 share one checkpoint: the application does not compile between the package raise and the fixes that follow it, so the checks must pass only at step 6. To abandon a step, return source, manifest and lockfile to the previous checkpoint together, reinstall from that lockfile and rerun its checks.

Read `references/<language>.md` for the frontend (`package.json` with `@cratis/components` → typescript) for commands, codemod behavior and the mapping tables. This profile ships only the TypeScript reference.

1. **Baseline on Components 3.** Done when every check passes and the rollback checkpoint is saved.
2. **Root imports, still on Components 3.** Preview and apply `cratis-components-remove-root-namespace-imports`, then resolve what it reports. The subpaths it writes exist in both majors. Done when the checks pass on Components 3, no component is imported from the package root, and the import-only checkpoint is saved.
3. **Raise the packages.** Raise `@cratis/components` to the latest Components 4 release. Add `pixi.js` when the inventory lists `Canvas` or `PivotViewer`. With `AutoCommandForm`, raise `@cratis/arc` and `@cratis/arc.react` together to 22.16.0 or later, inside the range Components declares. Then change by hand: stylesheet imports, the provider, removed subpaths and symbols, `pt` keys and CSS selectors, and the remaining rows of What changed. Done when the install ends without an unmet-peer report for `@cratis/components` and every item of inventory lists 2 to 4 and 7 is changed or deliberately kept. Type errors remain; do not checkpoint.
4. **Button props.** Preview and apply `cratis-components-button-variant-tone`. Done when it reports nothing and its `TODO(cratis-codemod)` comments are resolved.
5. **Change handlers.** Preview and apply `cratis-components-change-handler`. Done when it reports nothing and its `TODO(cratis-codemod)` comments are resolved.
6. **Run the checks.** Done when lint, type check, specs and production build pass, no `TODO(cratis-codemod)` is left, and the upgrade checkpoint is saved.
7. **Replace the application's own PrimeReact usage** in separate batches, as `cratis-components-choose-control` describes (`references/from-primereact.md`). Remove a PrimeReact package only when no import, provider, theme or tool still uses it. This step may follow the upgrade in later changes.

Step 2 comes first because the two later codemods find components through their subpath imports. Steps 4 and 5 write source for Components 4, so they come after step 3.

## Verify

1. Install from the lockfile, then run lint, type check and the production build.
2. Run the specs.
3. Search the source: no import of a component from the package root, no import from a removed subpath, no `TODO(cratis-codemod)`.
4. Open a page with a field, a table and a dialog in every host entry. Done when each has layout, the product's colors and a visible focus indicator, in every color scheme the application supports.
5. With the keyboard only: open and dismiss a dialog, move through a stepper, filter and page a table, enter a date, pick a dropdown value and act on a toast. Done when each works and every changed handler receives the value it expects.
6. No event, projection, read model or HTTP contract changes in this move, so no replay and no document diff is needed.

If a changed control loses behavior the application needs, stay on the last passing checkpoint until it is resolved.

## Finish

Merge the upgrade, then reinstall the AI corpus with the previous profile list: `cratis ai install --profiles <previous> --harnesses <previous> --languages <previous>`. Done when `.cratis/ai.json` no longer lists `cratis/migrate/components-3-to-4` and this skill is gone.

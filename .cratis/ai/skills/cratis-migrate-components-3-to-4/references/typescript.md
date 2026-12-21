# Components 3 to 4 in TypeScript: codemods and mappings

## Contents

- Run a codemod
- What each codemod does and refuses
- Dependencies
- Stylesheets
- Removed root namespaces
- Removed subpaths and symbols
- Provider
- Parts and selectors
- Controls that behave differently
- Avoid

## Run a codemod

Prerequisite: the application has `@cratis/components` 3 or 4 installed, and you are following Order in this skill. Paths and names in examples are illustrative.

All three commands ship in `@cratis/components.migrator`, which is released with the same version number as `@cratis/components`. Run them from the application directory whose installed Components package is being upgraded. Keep the migrator inside major 4; never use `latest`.

```sh
TOOLING_RANGE='^4.0.0'

# Preview: writes nothing.
npx --package "@cratis/components.migrator@$TOOLING_RANGE" \
  cratis-components-remove-root-namespace-imports --check src

# Apply.
npx --package "@cratis/components.migrator@$TOOLING_RANGE" \
  cratis-components-remove-root-namespace-imports src
```

- The other two commands, `cratis-components-button-variant-tone` and `cratis-components-change-handler`, take the same form. With pnpm use `pnpm dlx --package …`, with Yarn 2 or later `yarn dlx --package …`.
- The path argument (`src` here) only selects the files to scan. The installed `@cratis/components` is resolved from the working directory, so run from the application directory.
- `--check` exits non-zero when a rewrite is pending or a case needs manual review. That exit does not mean the tool failed.
- An apply run rewrites the safe cases, reports the rest and exits non-zero while any refused case remains.
- Before scanning, the migrator checks the installed `@cratis/components`. It accepts Components 3 or Components 4, and otherwise scans and writes nothing.
- Requires Node.js 20 or later. The codemods bring their own TypeScript, scan `.js`, `.jsx`, `.mjs`, `.cjs`, `.ts`, `.tsx`, `.mts` and `.cts` recursively, skip `node_modules` and `dist`, and are safe to rerun.
- A codemod does not remove imports it leaves unused. Run the formatter and lint afterwards.
- Pass `--package <name>` when the application installs Components under another package name.

**Coming from Components 2 or older (edge case):** the migrator refuses the installed package. Change the imports by hand, install Components 4, then run the codemods.

## What each codemod does and refuses

| Codemod | Rewrites | Leaves for you (reported) |
| --- | --- | --- |
| `cratis-components-remove-root-namespace-imports` | `import { X } from '@cratis/components'` to `import * as X from '@cratis/components/<subpath>'`, and `export { X } from '@cratis/components'` to `export * as X from '@cratis/components/<subpath>'`, for every root namespace. Aliases and type-only imports are kept; an import that mixes a setup symbol with a namespace is split. | Whole-package imports (`import * as`, default, `import = require`), dynamic `import()`, `require()`, `export *` re-exports, side-effect imports, unknown symbols, and the `Compatibility` namespace with its pass-through exports. A statement with one refused name is left whole. |
| `cratis-components-button-variant-tone` | Literal `Button` props: `text` → `variant='ghost'`, `link` → `variant='link'`, `outlined` → `variant='outline'`, `rounded` → `shape='pill'`, and `severity` → `tone` (`secondary`, `contrast` → `neutral`; `info`, `help` → `accent`; `success` → `positive`; `warn` → `caution`; `danger` → `critical`). With several old variant props, `link` wins over `text`, and `text` over `outlined`. `severity='contrast'` also adds `variant='solid'` when no other variant applies. A literal new prop that is already there wins. | Dynamic values, JSX spreads, duplicate props, and a new prop with a non-literal value beside the old prop it replaces. |
| `cratis-components-change-handler` | A callback that only forwards one event field, on a standalone `Dropdown` `onChange` and on a command form field's `onValueChange`: it now receives the value itself. The field is `event.value` for `Dropdown`, `DropdownField` and `MultiSelectField`, `target.value` for the text, password, text area and color fields, `target.checked` for the checkbox and toggle fields, and `target.valueAsNumber` for the number and slider fields (`currentTarget` likewise). | Callbacks with several statements, several uses of the event, or use of the native event. An `event.value` callback whose parameter is not typed as `DropdownChangeEvent`, because `.value` may belong to the selected value. `onChange` on a command form field. |

```tsx
// Before
<Button outlined rounded severity='warn'>Review</Button>
<Dropdown onChange={(event: DropdownChangeEvent<Role>) => setRole(event.value)} />

// After
<Button variant='outline' shape='pill' tone='caution'>Review</Button>
<Dropdown onChange={(value) => setRole(value)} />
```

- The first codemod keeps namespace access (`Canvas.Canvas` still resolves). Converting to named imports is optional cleanup by hand.
- The Button codemod removes an old prop only when discarding its value cannot change what runs: a bare prop or a literal value. When the value is an expression that would no longer be evaluated, as `text` in `<Button link text={record()} />`, the whole prop group stays unchanged and is reported for manual review.
- A refused case stays unchanged and is reported. The Button and change-handler codemods also mark it with one `TODO(cratis-codemod)` comment, with three exceptions that are reported only: a Button prop that is not safe to remove (above), an untyped `event.value` callback and `onChange` on a command form field.
- A command form field's `onValueChange` already receives the value on the latest Components 3 release, and `onChange` is not a prop of a field in either major. Expect no rewrite on fields. If the codemod reports a field `onChange`, move the side effect to the enclosing `CommandForm`'s `onFieldChange(command, fieldName, oldValue, newValue)`.
- After the change-handler codemod, remove every `DropdownChangeEvent` type import: Components 4 does not export the type.

## Dependencies

- Components 4 has no PrimeReact, PrimeIcons or Prime theme dependency. Uninstall those packages only when the application no longer imports them directly; otherwise keep them, with their provider, CSS and license, for the surfaces that still use them.
- `pixi.js` is an optional peer, `^8.20.0`. Install it when the application imports from the `Canvas` or `PivotViewer` subpath, and keep one resolution of it in the application.
- Components 4 declares `@cratis/arc` and `@cratis/arc.react` from 20.3.1 up to, not including, 26. `AutoCommandForm` needs 22.16.0 or later, which honors an explicit field name. Raise the two Arc packages together, to the same version.
- React 19 stays the required React major.
- Add the recommended config of `@cratis/eslint-plugin-components` (major 4, needs ESLint 9 or later) after `@cratis/eslint-config`. Its `no-root-barrel-import` rule keeps root namespace imports from returning.

## Stylesheets

Import `@cratis/components/tokens`, then `@cratis/components/styles`, once in every host entry. Add `@cratis/components/theme` for the Cratis baseline look, or leave it out and assign the `--cratis-*` tokens yourself. The setup, the tokens and the scheme selectors are in `cratis-components-theme-application`.

## Removed root namespaces

The package root exports the provider, its configuration, message and icon types, and their helpers. Every component comes from its subpath.

| Components 3 root namespace | Subpath |
| --- | --- |
| `Canvas`, `Chat`, `CommandDialog`, `CommandForm`, `Common`, `DataPage`, `DataTables`, `Dialogs`, `Display`, `Dropdown`, `Filter`, `Notifications`, `ObjectContentEditor`, `ObjectNavigationalBar`, `PivotViewer`, `SchemaEditor`, `TimeMachine`, `Toolbar` | `@cratis/components/<same name>` |
| `Types` | `@cratis/components/types` |
| `CommandStepper` | The codemod maps the namespace to `@cratis/components/CommandDialog`, because the old namespace was that whole module. In new code import the `CommandStepper` component from `@cratis/components/CommandStepper`. |
| `Compatibility` | None. Replace its contracts with the typed parts of each component, then delete the import. |

`@cratis/components/CommandForm/fields` and `@cratis/components/CommandForm` are the same module.

## Removed subpaths and symbols

| Removed | Do instead |
| --- | --- |
| `@cratis/components/styled`; `styledMode`, `StyledModeOptions`, `CratisPreset`, `primeReactStyles` | Remove the renderer configuration. Import `tokens`, `styles` and optionally `theme`; assign product values to `--cratis-*` tokens directly. |
| `@cratis/components/compatibility`; the `Compatibility` namespace and its pass-through contract, sentinel and assert helpers | Use each component's typed parts (`DialogParts`, `DataTableParts`, `TablePaginatorParts`, `StepperParts`, `ToolbarParts`) and `data-cratis-part` selectors. |
| `@cratis/components/primereact-v10-palette` | Map product tokens to `--cratis-*`, or use the baseline theme. |
| `primeReactCssLayer`, `primeReactCssLayerOrder` | Delete, unless the product still owns direct PrimeReact CSS. Layer order belongs in product CSS. |
| `cratisDarkModeSelector` | The product's own theme selector, with the matching `--cratis-*` values assigned under it. |
| `PivotViewerOptimized` | `PivotViewer`. |
| `CommandStepperContent` | No replacement. Use `CommandStepper` or `StepperCommandDialog`. |
| Internal helpers of `Canvas` (`getInitials`, `reactionsExcludingUser`, `matchCandidates`, `activeMentionQuery`, `applyMention`, `MentionApplied`, `EMOJI_CATALOG`, `EmojiCategoryKey`, `DEFAULT_EMOJIS`, `QUICK_ROW_SIZE`) and `Filter` (`buildFilterValues`, `buildRangeValues`, `RenderedHistogramBucket`) | No replacement. Inline the logic the application needs. |

## Provider

- `CratisComponentsProvider` takes locale, messages, icons, routing, dialog header actions and the toast region. Its options are in `cratis-components-theme-application`.
- Renderer keys in `value` are type errors: `license`, `theme`, `defaults`, `pt`, `ripple`, `unstyled` and z-index settings. Remove them. Configure a PrimeReact provider that is still needed on its own.
- `value.locales` is still accepted for the old paginator and date labels, and deprecated. Move them to `value.messages`.

## Parts and selectors

- `pt` stays, with new keys and plain HTML attributes as values. `ptOptions` and `unstyled` are accepted and do nothing.
- Check every `pt` key against the component's part type; every part is listed in `cratis-components-theme-application`, `references/parts.md`. Known keys that are no longer parts: `popup` on a dialog, and `theadRow` and `theadCell` on a data table.
- Replace selectors on PrimeReact markup (`.p-*` classes, `[data-scope]` and `[data-part]` attributes) with `[data-cratis-part='…']` selectors and the state attributes listed there, as `[data-cratis-part='step'][data-active='true']`.
- `Dropdown` still accepts `inputId` for `id` and `panelClassName` for the class of the `popover` part. Prefer the new names.

## Controls that behave differently

| Control | Change | Do |
| --- | --- | --- |
| `DatePickerInput` | Still takes and returns `Date \| null`. Formatting follows the locale; `dateFormat` is accepted and ignored. | Remove `dateFormat`. To change only the format, set `formatLocale` on the provider or the field. |
| `DataTableForQuery`, `DataTableForObservableQuery` | Without `serverQuery`, sorting and filtering apply to the loaded page; `clientFiltering` is accepted and does nothing. | Remove `clientFiltering`. Set `serverQuery` to pass filter arguments to the query and apply them before paging. |
| `RadioButtonField` | `name` is required. | Give every option bound to one property the same `name`. |
| An icon passed as a PrimeIcons class string | Still rendered as that class on an `<i>` element. `primeicons` is no longer a peer of Components. | Keep `primeicons` installed and its stylesheet imported in the application while class strings are in use, or pass a React icon component. |

## Avoid

- Raising the package before the root-import codemod has run and passed on Components 3.
- Running the Button or change-handler codemod before the raise.
- Fetching the migrator with `latest`.
- Treating a non-zero `--check` exit as a tool failure.
- Deleting a `TODO(cratis-codemod)` without resolving the case it marks.
- Uninstalling PrimeReact while a direct import of it remains.
- Recreating a product → PrimeReact → Cratis token chain. Map product values to `--cratis-*` directly.

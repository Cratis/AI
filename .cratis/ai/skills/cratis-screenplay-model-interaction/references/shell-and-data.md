# Shell, profile and design

## Contents

- Shell skeleton
- Design system and themes
- Check a screen in its real shell
- Stage behavior
- Design in Studio
- Design operations

Read this when you declare or debug the shared shell: layouts, templates, outlets, contributions, UI profiles, design systems, themes or sample data. Names are illustrative. This skeleton compiles as written once the referenced slices exist.

## Shell skeleton

```play
layout Workbench
  category "Shells"
  header
  nav pane
  main page routed primary
  content
  outlet sidebar of navigation in nav
    logo image "logo.svg" title "Facilities"
    default home title "Home" target Facilities
  outlet topActions of actions in header
    default help title "Help" runs refresh
  arrangement flow
    column
      header
      row gap 16
        nav width 240
        main grow

ui profile Desk
  target platform web
  target size regular
  theme Plain
  root template Workbench
  identity
    name "Facilities"
    logo initials "FA"
  appearance
    color scheme system
  packages
    core
  sample data
    active Demo

sample data Demo
  shape WorkOrder
    row
      location = "Lobby"

module Facilities
  dialog template ConfirmClose
    category "Dialogs"
    content
    outlet footer of actions
      default cancel title "Cancel" runs close
      default ok title "Close it" runs submit

  screen template Board
    category "Pages"
    fits slot main
    content

  outlet topActions extends
    hide help
    group more title "More" icon dots
      button report title "Report" slice ReportFault

  contribute to sidebar
    navigate to WorkOrders
    label "Work orders"
    order 10
```

- A layout or template lists outlet items as `default <id> …`. A refinement (`outlet <name> extends`) or a `contribute to` uses the item keyword (`button`, `group`, `filter`, `tab`, `stat`, `item`).
- Give every template a `category` (`PLAY0720`). A root template needs a `content` slot. A stat reads a single-result query. A button's slice needs a screen when its command takes input.

## Design system and themes

A design system declares tokens once, and each `theme` implements it with a value for every color token in every mode:

```play
design system FacilitiesDesign
  modes light, dark
  default theme Plain
  tokens
    color
      surface "page background"

theme Plain
  implements FacilitiesDesign
  compatible with core
  palette
    white = "#FFFFFF"
    ink = "#111827"
  light
    color.surface = palette.white
  dark
    color.surface = palette.ink
```

## Check a screen in its real shell

1. Find the active UI profile and its root template. The layout owns the shell outlets; modules extend and contribute to them. A toolbar button that opens a StateChange slice doesn't declare a second command or change the routed screen.
2. Resolve a component through the profile's packages: later packages shadow earlier ones, `core` is the fallback, and `Package.Component` pins one. If the look differs, check the profile's theme before changing a design-system token.
3. For a free screen, check that every adopting slice provides each need with the right cardinality, fields and arguments. An unadopted screen is design-only and proves no route or query.
4. Follow a real submission: the form sends the command once with the intended inputs, not the table's selected key. A UI export or an admitted screen does not prove that every gesture works on the target.

A collection filter narrows rows; it is not tenant isolation. Check cross-tenant denial on the backend, not through a hidden filter or a disabled control.

## Stage behavior

- A plain `for item` action is disabled without one selected row from the current screen's tables or boards. A row menu supplies its own row. Keep a summary-only detail screen read-only unless its action can run without row selection.
- Guarded actions and guarded `click`, `double click`, `select` and `change` interactions use `item.<field>` comparisons with literals. An unevaluable condition refuses the selection; unsupported actions or interactions are refused (`STAGE-SCENE-ACTION-001`, `STAGE-SCENE-INTERACTION-001`), never run unguarded.
- A double click does not first run the single-click handler. After an item `on change` on a component that presents items (such as a board), Stage re-reads the queries.
- In the default Scene composition, `choose from` can be kept as a plain input (`STAGE-SCENE-FORM-004`); toolbar item parameters and non-emphasis presentation are omitted (`STAGE-SCENE-TOOLBAR-001`, `STAGE-SCENE-TOOLBAR-002`). Check the actual target rather than treating compilation as a rendering test.

## Design in Studio

Studio's Design canvas edits screen presentation, not slice behavior. Designed screens are stored as Screenplay; a slice must adopt a free screen before it appears in the application UI contract.

1. Read the current screen and its revision, then query the active catalogue for templates, outlets, components, property kinds and choices, variants, tokens and profile values. Use the component and template list/describe tools, the design-system and model query tools, and read comments tied to the selection. Bind only the model's available shapes, queries and commands. Use the selected screen or stable element ID as the target. If the session restricts the template set, choose only from that set; catalogue membership alone does not override it. Respect outlet acceptance and capacity and use variants exposed by both the package and the design system.
2. Prefer checked operations for existing screens. Start a screen on an approved template with `addScreen`; use the whole-screen write when the new screen needs authored Screenplay content. That write takes exactly one free screen and any shape declarations it needs. Read the host's tool schemas rather than assuming how tool names are exposed.
3. Submit related edits together. `ApplyOperations` checks them in order against a working design and commits the batch only if the edits and the resulting Screenplay pass. If the batch fails, none of its edits persist, even when an individual outcome says it passed. Check the top-level `applied`, diagnostics and `changed` screens; verify each recorded revision (or the screen set for removal or reorder) after the turn before reporting a change.
4. On refusal, read the code, reason and any alternatives. Retry an allowed alternative only if it satisfies the intent. Do not add HTML, CSS, or per-element colors, shadows, or pixel spacing. Offer a supported variant, compatible profile setting, or a design-system proposal instead. If the design system lacks a token, variant, word, template or component, propose it to the draft for separate review and activation; the proposal changes no screen.
5. Offer variations or tweaks when the person should choose. Variations can rearrange a screen on other allowed templates or use whole Screenplay candidates via the variation tool. Tweaks address values the design already exposes: a profile choice or accent hue, a component choice property, or a token. Offering either changes nothing; only a later choice applies an edit, and a token tweak proposes a draft change instead. Finish the turn with the actual result or refusal, not a promise that a proposal has been applied.

## Design operations

Send an array of objects with a case-sensitive `op`. For element operations, name exactly one target (`screen` or, when editing a template, `template`). An `element` identifies an existing element by ID.

- `addScreen` — `name`, `template`: add a screen on an approved template and append it to the screen set.
- `removeScreen` — `name`: remove a screen from the design; check for links left dangling.
- `moveScreen` — `name`, `index`: reorder an existing screen in the screen set.
- `addTemplate` — `name`, `slots`, optional `displayName`, `description`, `fitsSlot`, `type`, `arrangement`, `outlets`: declare a new template in template mode. A slot has `name` and can set `description`, `optional`, `primary` and `accepts`.
- `addSlot` — `template`, `slot`, optional `index`: add a slot to an editable template.
- `removeSlot` — `template`, `slot` name: remove a slot that the arrangement does not reference.
- `arrange` — `template`, `arrangement`: replace the arrangement with one using the template's declared slots.
- `insert` — `outlet`, `component`, optional `index`, `id`, `props`: place a catalogue component; omit `id` to generate one.
- `set` — `element`, `prop`, `value`: set a declared property to an allowed value.
- `remove` — `element`: delete an element from its outlet.
- `move` — `element`, `outlet`, optional `index`: move an element to an outlet that accepts it, or change its position.
- `link` — `element`, `to`, optional `prop`: point a navigable element at an existing screen.
- `profile` — `key`, `value`: change the active profile's `theme`, `colorScheme`, `accent`, `corners`, `font`, `rootTemplate` or `newScreenTemplate`.
- `variations` — `screen`, optional `templates`: offer up to three layouts; do not select one on the person's behalf.
- `tweaks` — `controls`: offer up to five choices or hue controls with `label`, `kind`, `address`, and optional `options`; do not change the values on offer.
- `refuse` — `code`, `reason`, optional `alternatives`: record an unavailable request, not a design edit. In a mixed batch it records the refusal only if the real edits succeed; it is not an instruction to abort those edits.

Each refusal alternative has a `label` and can carry `operations` or a design-system `proposal`. Alternatives are not applied by recording the refusal.
A tweak `address` names a `kind` and its target: `profile` with `key`, `property` with `screen` (or `template`), `element` and `prop`, or `token` with its `token` address. Use `kind: "hue"` on the control for the accent or a color token; use `kind: "choice"` for predefined values, optionally narrowing the offered `options` to allowed choices.

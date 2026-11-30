# Cratis Components accessibility in TypeScript (React)

## Contents

- Provider and localization
- Naming controls
- Field errors and descriptions
- Dialog focus and dismissal
- Keyboard models
- Status and announcements
- Page structure and visuals

Sections match the capability catalog in the skill. Import from the `@cratis/components/<Area>` subpath named in each section. Names in examples are illustrative.

## Provider and localization

Mount `CratisComponentsProvider` (`@cratis/components/Common`) once at the root. `value.locale` is a BCP 47 tag; `value.messages` takes partial groups that deep-merge over `cratisDefaults` (also exported from `Common`). Pass `toaster` to mount the built-in toaster.

```tsx
import { CratisComponentsProvider } from '@cratis/components/Common';

<CratisComponentsProvider
    value={{
        locale: 'nb-NO',
        messages: {
            dialog: { ok: 'OK', cancel: 'Avbryt', yes: 'Ja', no: 'Nei', close: 'Lukk', refused: 'Handlingen ble ikke fullført.' },
            paginator: { navigation: 'Sider', page: (page) => `Side ${page}` },
            notifications: { dismiss: 'Lukk', region: 'Varsler' },
        },
    }}
    toaster
>
    <App />
</CratisComponentsProvider>
```

Switch language (locale and `messages` together) and confirm the dialog buttons, paginator and toast close button speak the new text. If they stay English, the provider is not above the component or the group key is misspelled.

| Group (`value.messages.*`) | Keys | Instance override |
| --- | --- | --- |
| `dialog` | `ok`, `cancel`, `yes`, `no`, `close`, `refused` | `Dialog`/`CommandDialog`: `okLabel`, `cancelLabel`, `yesLabel`, `noLabel`, `closeAriaLabel`; per refusal: `Dialog.refusalFeedback`, `CommandDialog.validationAnnouncement` |
| `stepper` | `next`, `previous`, `submit` | `CommandStepper`/`StepperCommandDialog`: `nextLabel`, `previousLabel`, `okLabel`; `StepperCommandDialog` footer: `cancelLabel` (with `showCancel`) |
| `paginator` | `navigation`, `first`, `previous`, `next`, `last`, `page(page)`, `pages`, `range(start, end, total)` | `DataTableForQuery`, `DataTableForObservableQuery`, `DataPage`: `paginatorAriaLabels`; `TablePaginator`: `ariaLabels` |
| `dataTable` | `selectRow`, `selectAllRows`, `sortAscending`, `sortDescending`, `search`, `searchAriaLabel`, `loading`, `failed`, `unauthorized`, `filteredEmpty`, `filteredEmptyServer` | query tables and `DataPage`: `loadingMessage`, `failureMessage`, `unauthorizedMessage`, `filteredEmptyMessage`, `globalSearchAriaLabel` |
| `columnFilter` | `filterTriggerAriaLabel(field)`, `valueAriaLabel(field)`, `matchModeAriaLabel`, `matchModeLabel(mode, defaultLabel)`, `clear`, `apply`, `true`, `false` | `Column`: `filterLabels` (partial; defaults in `defaultColumnFilterMenuLabels`) |
| `filter` | `label`, `searchAriaLabel` | `FilterPanel`: `aria-label`, `searchAriaLabel`; `FilterDefinition.searchAriaLabel`; `CheckboxListFilter`: `searchAriaLabel` |
| `toolbar` | `label`, `closeDrawer` | `Toolbar`: `aria-label`, `aria-labelledby`; `ToolbarFolder`: `closeLabel` |
| `notifications` | `dismiss`, `region` | `Toaster`: `dismissAriaLabel`, `regionAriaLabel` |
| `dropdown` | `showOptions`, `clearSelection` | `Dropdown`: `pt.trigger['aria-label']` for a filtered dropdown's options button, `pt.clear['aria-label']` for the clear action |
| `datePicker` | `today`, `clear`, `openCalendar`, `previousMonth`, `nextMonth`, `label` | `DatePickerInput`: `todayLabel`, `clearLabel`, `openCalendarLabel`; `CalendarField`: `openCalendarLabel` |

Component label sets take a `labels` prop instead, merged key by key over English defaults, so pass only the translated keys: `SchemaEditor` (keys in `defaultSchemaEditorLabels`), `MarkdownEditor` (`defaultMarkdownEditorLabels`), `IconPicker` (`defaultIconPickerLabels`), `TimeMachine` (`defaultTimeMachineLabels`), the configuration editor (`defaultOrderedItemLabels`, `defaultPropertyControlsLabels`), `PivotViewer` (`PivotViewerLabels`; `loadingLabel` wins over `labels.loading`), `Canvas` (`controlsLabels`, type `CanvasControlsLabels`), the canvas chat (`ChatLabels` and related `*Labels` types from `Canvas`) and the chat sidebar (`ChatSidebarLabels`, which nests `conversation` and `topicList` labels, from `Chat`).

```tsx
<PivotViewer data={sensors} dimensions={dimensions} cardRenderer={toCard} labels={{ filters: 'Filtre', search: 'Søk' }} />
```

## Naming controls

| Control | Props |
| --- | --- |
| `Dropdown` (`Dropdown`), `ComboBox` (`Common`) | `id` with `<label htmlFor>`, or `aria-label` / `aria-labelledby`; `aria-describedby`; `Dropdown` with `filter`: `pt.trigger['aria-label']` names the options button (else `messages.dropdown.showOptions`, else `'Show options'`) |
| `NumberInput` (`Common`) | `<label htmlFor>` plus the label's id in `aria-labelledby`, or `aria-label` |
| `ToggleGroup`, `Tabs`, `TagGroup` (`Common`) | `aria-labelledby` (or `aria-label`); `ToggleGroup`/`TagGroup` also `aria-describedby`; `TagGroup.removeLabel(value)`, `removeIcon` |
| `DatePickerInput` (`Common`) | `aria-label` or `aria-labelledby` on the group; fallback `pt.input['aria-label']`, `placeholder`, `messages.datePicker.label`, `'Date'` |
| `IconButton` (`Common`) | `aria-label` (required), `icon`; `tooltip`, `tooltipOptions` |
| `Button` (`Common`) | `label`, `aria-label`, `tooltip`, `tooltipOptions`, `loading` |
| `Tooltip` (`Common`) | `content`, `position`, `disabled`; exactly one focusable child |
| `Toolbar` (`Toolbar`) | `aria-label`, `aria-labelledby`, `orientation`, `focusMode` |
| `ToolbarButton`, `ToolbarFolder`, `ToolbarFanOutItem` | `title` (required), `title` (required) plus `closeLabel`, `tooltip` (required) |
| `ActionMenubar` (`Common`) | `aria-label` (no default); each `ActionMenuItem` needs `label` or a self-naming `template` |
| Command fields (`CommandForm`) | `title` (name fallback), `aria-label`, `aria-describedby`, `id`; `RatingField.starAriaLabel(starValue)`, `ChipsField.removeAriaLabel` (string or `(item, index) => string`), `CalendarField.openCalendarLabel` |
| `Chip` (`Display`) | `removable`, `onRemove`, `removeAriaLabel` |
| `ObjectNavigationalBar` | `backLabel` (name and tooltip) |
| `DataPage` (`DataPage`) | `actionsAriaLabel` (default `'Actions'`), `globalSearchAriaLabel`, `paginatorAriaLabels` |
| `FilterPanel` (`Filter`) | `aria-label`, `searchAriaLabel`, `clearFilterAriaLabel`, `clearRangeAriaLabel`, `anchorRef` (required) |
| `RangeHistogramFilter` (`Filter`) | `minimumAriaLabel`, `maximumAriaLabel`; `formatValue(value)` gives each slider's `aria-valuetext` and the bar endpoints; `itemsLabel` (default `'items'`) is the count unit in each bar's name |
| `Breadcrumbs` (`Common`) | `aria-label`, `items` |

```tsx
<label id='priority-label'>Priority</label>
<ToggleGroup aria-labelledby='priority-label' value={priority} onChange={setPriority} options={priorities} />

<IconButton icon={<TrashIcon aria-hidden='true' />} aria-label='Remove line' onClick={removeLine} />
```

Inspect the accessibility tree: each control should carry the label text as its name. If a group has no name, it was given `htmlFor` instead of `aria-labelledby`.

## Field errors and descriptions

Built-in command fields add an `${id}-errors` node to `aria-describedby` and set `aria-invalid` and `data-invalid`. Only add your own help text:

```tsx
<InputTextField<RegisterCustomer> value={c => c.email} title='Email' aria-describedby='email-help' />
<p id='email-help'>We send the receipt here.</p>
```

Submit invalid input and resolve each id in the input's `aria-describedby`: the help text and every error must be present. Treat the `-errors` id as a diagnostic, not a selector contract.

- `ComboBox`, `NumberInput`: `description`, `errorMessage`, `invalid`.
- Standalone controls (`Dropdown`, `DatePickerInput`, `TagGroup`, `ToggleGroup`): point `aria-describedby` at your rendered message; that is what assistive technology reads. Also set `invalid`: it sets `aria-invalid` on the dropdown, the date input group and the tag group's text entry, but on `ToggleGroup` it only sets `data-invalid` for styling.
- `CommandDialog.validationAnnouncement`: `(results: CommandValidationResults) => string`, used to translate the refusal summary.

## Dialog focus and dismissal

`Dialog`, `DialogInitialFocus` and `DialogRefusalFeedback` come from `@cratis/components/Dialogs`; `DialogButtons` and `DialogResult` from `@cratis/arc.react/dialogs`.

- `initialFocus`: `DialogInitialFocus.Confirm` (default, do not pass it), `DialogInitialFocus.Cancel`, `DialogInitialFocus.Content`. `CommandDialog` forwards it; `StepperCommandDialog` has no `initialFocus`.
- Dismissal: `dismissable`, `showCloseButton`, `closeOnEscape`, `dismissOnOutsideClick`; `closeAriaLabel` names the X.
- Busy: `isBusy` (a plain `Dialog` is not made busy by an async callback; `CommandDialog` manages it). `ProgressSpinner` (`Display`) renders `role='status'` named by `aria-label` (default `'Loading'`); `BusyIndicatorDialog` names its spinner with its message, else its title.
- Closing: `onConfirm` and `onCancel` close only by returning (or resolving) `true`; `onClose(result)` closes unless it returns `false`. Closing goes through the Arc dialog context, so a `Dialog` rendered inline must also hide itself through `visible`.
- Held keys: the confirm button ignores auto-repeated Enter and Space; a custom footer (`buttons` given as your own content) has no such guard.
- `Dialog.refusalFeedback`: `() => DialogRefusalFeedback | undefined`, where `DialogRefusalFeedback` is `{ message?: string; focus?: HTMLElement | null }`. `CommandDialog` has no `refusalFeedback`; translate its summary with `validationAnnouncement`.

Host the dialog with `useDialog` from `@cratis/arc.react/dialogs` (the default):

```tsx
const DeleteOrderDialog = () => (
    <Dialog
        title='Delete order'
        buttons={DialogButtons.YesNo}
        initialFocus={DialogInitialFocus.Cancel}
        onConfirm={deleteOrder}
    >
        The order and its lines are removed permanently.
    </Dialog>
);

export const OrderActions = () => {
    const [DeleteOrderDialogHost, showDeleteOrderDialog] = useDialog(DeleteOrderDialog);

    return (
        <>
            <Button label='Delete order' onClick={() => showDeleteOrderDialog()} />
            <DeleteOrderDialogHost />
        </>
    );
};
```

`deleteOrder` resolves `true` only when the deletion succeeded: that closes the dialog as Yes; anything else keeps it open, returns focus to Yes and announces `messages.dialog.refused`. No, Escape and the close button always close it, because there is no `onCancel` to refuse. Open the dialog with Enter and press Enter again: it must close as No, not delete.

Rendered inline instead, the dialog has no host to close it: pass `visible={isOpen}` and a single `onClose={async result => { if (result === DialogResult.Yes && !(await deleteOrder())) return false; setIsOpen(false); }}`. `useConfirmationDialog` (Arc) always focuses Ok or Yes; use a `Dialog` like the one above when a destructive confirmation must open on Cancel.

## Keyboard models

`ToolbarFocusMode` (`@cratis/components/Toolbar` or `Common`): `Arrows` (default, do not pass it), `SingleTabStop`, `None`; set through `focusMode` on `Toolbar` or `ActionMenubar`. In `SingleTabStop`, `pt.root.tabIndex` on a `ToolbarButton` or `pt.trigger.tabIndex` on a folder or fan-out trigger opts that tool out of the shared stop; `-1` removes it from navigation.

- `ToolbarButton.active` sets `aria-pressed`; omit it for momentary actions.
- `FilterDefinition.autoFocus` focuses an expanded group's search; `CheckboxListFilter.autoFocusSearch` does the same standalone. Set `aria-expanded` on the button passed as `anchorRef`.
- `DatePickerInput.readOnly` keeps segments focusable and blocks Alt+Arrow opening.

Test with role and name queries (`getByRole('button', { name: 'Project role' })` for a plain `Dropdown`, `getByRole('combobox', …)` for a filtered one). Do not select renderer class names, the internal overlay or its DOM.

## Status and announcements

- `Message` (`@cratis/components/Display`): `severity`, `text`; `live={false}` inside an existing live region.
- Query tables (`DataTableForQuery`, `DataTableForObservableQuery`) and `DataPage`: `emptyMessage` (required), `loadingMessage`, `failureMessage`, `unauthorizedMessage`, `filteredEmptyMessage`. A reload that already has rows keeps them and sets `aria-busy` (and `data-busy`) on the table or card list instead of showing the loading row.
- Card layout (query tables only): `mobileLayout='cards'` renders a `role='list'` of cards below `mobileBreakpoint` (CSS px, default 640); omit it to keep the table at every width. Card status messages use `role='status'`, failures `role='alert'`.
- `toast` (`@cratis/components/Notifications`): `toast.success({ title })` and the other severities; options `dismissible`, `duration` (`0` keeps it), `render` for a custom body; `toast.dismiss(id)` removes one. `setToastDispatch()` redirects toasts to your own system.
- `ErrorBoundary` (`Common`): `fallback` (node, or `(reset) => node`), `onError(error, errorInfo)`, `onReset()`.

```tsx
<ErrorBoundary
    fallback={reset => (
        <Message severity='error'>
            {t('orders.loadFailed')} <Button label={t('common.retry')} onClick={reset} />
        </Message>
    )}
    onError={(error, info) => logger.error(error, info)}
>
    <OrderList />
</ErrorBoundary>
```

A function fallback must call `reset`, or the section cannot recover without a reload.

## Page structure and visuals

- `Page` (`Common`): `title` (required), `showTitle` renders an `h1`, `landmark={false}` renders a `div` instead of `<main>`. `DataPage` takes the same `landmark`.
- `CommandForm` (`@cratis/arc.react/commands`) and `AutoCommandForm` (`@cratis/components/CommandForm`) render a native `<form>`; never nest them. Inside a `CommandDialog`, generate fields with `AutoCommandFields` (`@cratis/components/CommandForm`), never `AutoCommandForm`.
- Tokens: `--cratis-focus-ring`, `--cratis-focus-ring-inset`; target height `--cratis-control-height` (`2.75rem`), `--cratis-control-height-small` (`2.25rem`), `--cratis-control-height-large` (`3.25rem`). State hooks: `data-invalid`, `data-disabled`, `data-readonly` alongside `aria-*`; parts via `data-cratis-part` and typed `pt` keys.

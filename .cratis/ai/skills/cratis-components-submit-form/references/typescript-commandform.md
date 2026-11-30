# Inline CommandForm in TypeScript

## Contents

- Edit form on a page
- Submit from outside the form
- Inside the form
- Presentation and shared defaults

`CommandForm`, its hooks and display components import from `@cratis/arc.react/commands`; fields import from `@cratis/components/CommandForm`. Names are illustrative.

## Edit form on a page

Populate from a **single-item** query whose properties match the command by name; a collection query throws. Nothing closes or resets after success, so decide the follow-up in `onSuccess`.

```tsx
<CommandForm<UpdateSite> command={UpdateSite} populateFromQuery={SiteById}
    populateFromQueryArgs={{ siteId }} validateOn="both" onSuccess={() => setEditing(false)}>
    <CommandForm.Column>
        <InputTextField<UpdateSite> value={site => site.name} title="Name" />
    </CommandForm.Column>
    <button type="submit">Save</button>
</CommandForm>
```

`CommandForm.Column` does not position itself; supply the grid or flex container. `onBeforeExecute` is synchronous here: mutate and return the instance, never a spread copy.

## Submit from outside the form

Pass a stable ref from `useRef<CommandFormHandle>(null)` as `formRef` and call `formRef.current?.execute()`; it applies the same gates as the form's own submit. `onStateChange` receives `{ isExecuting, isValid, isAuthorized }` and accepts an inline function; use it to disable the outside button while executing or invalid. Calling the command instance's own `execute()` bypasses the form's custom-error gate; do not.

## Inside the form

- `useCommandInstance<UpdateSite>()` reads the form's command instance from a child; never construct a second command.
- `useCommandFormContext<UpdateSite>()` exposes the form's state and operations; it throws outside a form.
- `useIsCommandExecuting()` returns the busy flag, e.g. to disable the submit button.
- `<ValidationMessage<UpdateSite> value={site => site.name} />` shows one property's message where you place it; `ValidationSummary` is the default display for results no field claims.

## Presentation and shared defaults

- `showErrors={false}` hides field errors, the summary and the exception panel; place `ValidationMessage` yourself then.
- `exceptionMessage` is the safe text shown when the command throws; `exceptionDisplayComponent` receives `{ message }`, and `validationSummaryComponent` receives `{ validationResults }`.
- `fieldContainerComponent`, `fieldDecoratorComponent`, `errorDisplayComponent`, `tooltipComponent`, `errorClassName` and `iconAddonClassName` restyle field chrome; avoid announcing the same error twice.
- `<CommandFormDefaults value={{ validateOn: 'both', showTitles: false }}>` sets these presentation and validation settings for a subtree; explicit props win.

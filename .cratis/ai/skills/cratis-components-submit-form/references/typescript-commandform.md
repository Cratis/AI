# Inline CommandForm in TypeScript

## Contents

- Edit form on a page
- Submit from outside the form
- The execute() result
- Inside the form
- Context operations
- Validation state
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

## The execute() result

`formRef.current.execute()` has two kinds of outcome. A refusal is returned: the promise resolves to a command result whose `isSuccess` is `false`. A broken execution is thrown: the promise rejects. Branch on the result to detect a refusal; `try`/`catch` never sees one.

The form calls its callbacks before the promise resolves but does not await them. An `async` callback is still running when `execute()` resolves, and its rejection is not reported through `execute()`; handle errors inside it.

| Outcome | Result | Callbacks, in order |
| --- | --- | --- |
| Succeeded | `isSuccess` is `true`; `response` holds the response | `onSuccess(response)` |
| Refused or failed by the server | `isSuccess` is `false`; read `isValid` with `validationResults`, `isAuthorized`, and `hasExceptions` with `exceptionMessages` | `onFailed(result)`, then as they apply `onException`, `onUnauthorized`, `onValidationFailure` |
| Stopped by a custom field error | A validation failure with one result per custom error; nothing was sent | `onFailed(result)`, then `onValidationFailure` |

A transport failure, such as a lost connection, also resolves to a failed result with the cause in `exceptionMessages`; it does not reject the promise. The promise rejects in two cases: your own code throws synchronously, in `onBeforeExecute` or in a callback, or the command instance has no `execute` method, which means the form was given something other than a generated command. The form shows nothing for a rejection, so catch it.

The handle also exposes `isExecuting`, `isValid`, `isAuthorized` and `validation` as live values. Read them in an event handler; for rendering use `onStateChange`, which reports the same four.

## Inside the form

- `useCommandInstance<UpdateSite>()` reads the form's command instance from a child; never construct a second command.
- `useCommandFormContext<UpdateSite>()` exposes the form's state and operations; it throws outside a form.
- `useIsCommandExecuting()` returns the busy flag, e.g. to disable the submit button.
- `<ValidationMessage<UpdateSite> value={site => site.name} />` shows one property's message where you place it; `ValidationSummary` is the default display for results no field claims.

## Context operations

`useCommandFormContext<UpdateSite>()` returns the form's state and these operations:

| Member | Use |
| --- | --- |
| `commandInstance` | The form's command instance; read values from it |
| `setCommandValues(values)` | Set the command properties present on `values` from code, such as a computed default; other properties keep their values |
| `getFieldError(propertyName)` | The message shown for one property: a custom error first, otherwise the command result's message for it |
| `setCustomFieldError(fieldName, message)` | Add a client-side error that blocks execution; pass `undefined` to clear it |
| `commandResult` | The last result applied to the form |
| `setCommandResult(result)` | Apply a result from code; `useSetCommandResult()` returns the same function |
| `isValid`, `isAuthorized`, `isExecuting` | The same flags `onStateChange` reports |
| `validation` | The validation state below |

Use `setCustomFieldError` for a rule only the client can check, such as two fields that must agree. While any custom error is set, `isValid` is `false` and `execute()` stops before sending.

## Validation state

`validation` (from the context, the handle or `onStateChange`) has one snapshot per channel: `client` for rules run in the browser and `server` for rules run by asking the backend.

| Field | Values |
| --- | --- |
| `pending` | `true` while a validation is running or, for the server, waiting behind the throttle |
| `freshness` | `unvalidated` (no verdict), `stale` (the verdict describes earlier values) or `current` |
| `verdict` | `unknown`, `valid`, `invalid` or `error` (the attempt failed, so nothing is known about the rules) |
| `notRunReason` | Why the channel did not run: `unauthorized`, `missingHandler` or `serverValidationDisabled` |

- Treat the server's rules as passed only when `server.freshness` is `current` and `server.verdict` is `valid`.
- A `stale` or `pending` channel means "not known yet": show progress, not success.
- `serverValidationDisabled` means `autoServerValidate` is off; the server's verdict then arrives only with the executed command's result.
- The backend decides on execution whatever this state says. Use it for feedback, never as authorization.

## Presentation and shared defaults

- `showErrors={false}` hides field errors, the summary and the exception panel; place `ValidationMessage` yourself then.
- `exceptionMessage` is the safe text shown when the command throws; `exceptionDisplayComponent` receives `{ message }`, and `validationSummaryComponent` receives `{ validationResults }`.
- `fieldContainerComponent`, `fieldDecoratorComponent`, `errorDisplayComponent`, `tooltipComponent`, `errorClassName` and `iconAddonClassName` restyle field chrome; avoid announcing the same error twice.
- `<CommandFormDefaults value={{ validateOn: 'both', showTitles: false }}>` sets these presentation and validation settings for a subtree; explicit props win.

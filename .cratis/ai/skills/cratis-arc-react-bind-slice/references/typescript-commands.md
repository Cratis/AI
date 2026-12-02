# Commands in React

## Contents

- Execute an action
- Classify a refusal
- Edit against a baseline
- Validate without executing
- Aggregate a section with CommandScope
- Outside React

`ScheduleVisit`, `RenameVisit` and their properties are illustrative; use the application's generated commands, imported from the module the generator emitted (`./proxies` below).

## Execute an action

```tsx
import { useState } from 'react';
import { ScheduleVisit } from './proxies';

export function ScheduleButton({ siteId, date }: { siteId: string; date: Date }) {
    const [command] = ScheduleVisit.use();
    const [status, setStatus] = useState('');
    const [busy, setBusy] = useState(false);

    const schedule = async () => {
        setBusy(true);
        try {
            command.siteId = siteId;
            command.scheduledFor = date;
            const result = await command.execute();
            setStatus(result.isSuccess ? 'Visit scheduled.' : describeRefusal(result));
        } catch {
            setStatus('The request did not complete. Check the list before retrying.');
        } finally {
            setBusy(false);
        }
    };

    return <>
        <button disabled={busy} onClick={schedule}>Schedule visit</button>
        <p role="status">{status}</p>
    </>;
}
```

`ScheduleVisit.use({ siteId })` seeds initial values; the returned `setCommandValues(values)` assigns several properties at once and `clearCommandValues()` empties them.

## Classify a refusal

```ts
import { CommandResult } from '@cratis/arc/commands';

export function describeRefusal(result: CommandResult<unknown>): string {
    if (result.isSuspended) return 'Scheduling is temporarily suspended.';
    if (result.isNotAvailable) return 'Scheduling is not available.';
    if (!result.isAuthorized) return 'You are not allowed to schedule visits.';
    if (result.isMissingHandler) return 'Scheduling is not available.';

    const findings = result.validationResults;
    if (findings.some(finding => finding.reason === 'concurrencyViolation' && ['ReadChanged', 'ReadIncomplete'].includes(finding.reasonDetail ?? ''))) {
        return 'What you read changed before saving. Nothing was saved; review it and submit again.';
    }
    if (findings.some(finding => finding.reason === 'concurrencyViolation')) {
        return 'The visit changed while you were working. Review it and try again.';
    }
    if (result.isRetryable) return 'Try again in a moment.';
    if (!result.isValid && findings.some(finding => finding.members.includes('scheduledFor'))) {
        return 'Choose another date.';
    }
    return 'The visit could not be scheduled.';
}
```

A result has `isSuccess`, `isAuthorized`, `isValid`, `hasExceptions`, `validationResults`, `exceptionMessages`, `exceptionStackTrace`, `authorizationFailureReason`, `isRetryable`, `errorCode`, `isMissingHandler`, `isNotAvailable`, `isSuspended`, `response` (typed, only on success) and `correlationId`. Each finding has `severity`, `message`, `members` (property names, for matching fields), `reason` and `reasonDetail`.

The `reason` of a finding is one of `rule`, `concurrencyViolation`, `constraintViolation`, `validatorFailed`, `dependencyUnavailable`, `malformedRequest` or `frameworkFailure` (`concurrencyViolation` and `constraintViolation` come with Chronicle); `reasonDetail` narrows it. Treat an unknown reason as `rule`. Use them to select application-approved copy. Exception messages and stack traces are diagnostics.

The result also chains callbacks for simple cases:

```ts
(await command.execute())
    .onSuccess(() => setStatus('Visit scheduled.'))
    .onValidationFailure(findings => showFieldErrors(findings))
    .onUnauthorized(() => setStatus('You are not allowed to schedule visits.'))
    .onException(() => setStatus('The visit could not be scheduled.'));
```

Each callback runs only when its condition holds and returns the result for further chaining: `onSuccess(response)`, `onFailed(result)` (any unsuccessful result), `onValidationFailure(findings)`, `onUnauthorized()`, `onNotAvailable()`, `onSuspended()` and `onException(messages, stackTrace)`. Several can fire for one result, so use the ordered classification above when exactly one message must win.

### Save despite warnings

Each finding has a `severity` (`ValidationResultSeverity` from `@cratis/arc/validation`: `Information`, `Warning`, `Error`). Findings up to the allowed severity do not block:

```ts
import { ValidationResultSeverity } from '@cratis/arc/validation';

let result = await command.execute(ValidationResultSeverity.Information);
const onlyWarnings = !result.isValid && result.validationResults.every(finding => finding.severity === ValidationResultSeverity.Warning);
if (onlyWarnings && await confirmWarnings(result.validationResults)) {
    result = await command.execute(ValidationResultSeverity.Warning);
}
```

`execute(undefined, true)` is the shorthand that ignores warnings. Errors block by default: `Error` as the allowed severity lets them through only when the backend allows that for the command or the host. A blocking severity fixed by the generated command or the server cannot be relaxed from the client.

## Edit against a baseline

```tsx
const [command] = RenameVisit.use();

useEffect(() => {
    command.setInitialValues({ visitId: visit.id, title: visit.title });
}, [visit.id]);

<input aria-label="Title" value={command.title ?? ''} onChange={event => { command.title = event.target.value; }} />
<button disabled={!command.hasChanges} onClick={() => command.execute()}>Save</button>
<button disabled={!command.hasChanges} onClick={() => command.revertChanges()}>Undo</button>
```

Seed the baseline once per key; never let a later query emission overwrite a draft the user has changed. A successful `execute()` already makes the submitted values the baseline, so edits typed while the request ran stay marked as changes; do not rebase after saving. Call `setInitialValuesFromCurrentValues()` only to deliberately accept the current draft as the baseline.

## Validate without executing

```ts
const local = command.validateClientSide();   // generated rules and required properties, synchronous
const full = await command.validate();        // client rules, then the server's validation endpoint
```

Both return a command result; neither performs the command. Server validation is early feedback, not a permission check or a guarantee that execution will succeed.

A result describes the draft it was sent for. When you show validation yourself:

- Keep a revision counter. Bump it on every edit and when saving starts, and apply a `validate()` result only while its revision is still current.
- On blur, replace that field's messages with `result.validationResults.filter(r => r.members.includes(field))`, even when the list is empty, so a fixed field clears. `CommandResult` has no `hasErrors` or `getErrorsFor`.
- To save, always call `execute()`, even after a passing `validate()`: it checks the client rules again and the server decides. Take the status and messages from its result (`isSuccess`, `validationResults`), and disable the inputs and the button while it runs so the result matches the draft on screen.

## Aggregate a section with CommandScope

```tsx
import { useState } from 'react';
import { CommandScope, useCommandScope } from '@cratis/arc.react/commands';

import { RenameVisit } from './proxies';

type Draft = NonNullable<Parameters<typeof RenameVisit.use>[0]>;

function Editors({ initial }: { initial: Draft }) {
    const scope = useCommandScope();
    const [command, setDraft] = RenameVisit.use(initial);
    const [status, setStatus] = useState('');
    const disabled = !scope.hasChanges || scope.isPerforming;

    async function save() {
        try {
            const result = await scope.execute();
            setStatus(result.isSuccess ? 'Saved.' : 'Not all changes were saved.');
        } catch {
            setStatus('Save interrupted. Check which changes were saved before retrying.');
        }
    }

    function discard() {
        scope.revertChanges();
        setDraft({ visitId: command.visitId, title: command.title });
        setStatus('');
    }

    return <>
        <input aria-label="Title" value={command.title ?? ''}
            onChange={event => setDraft({ visitId: command.visitId, title: event.target.value })} />
        <button disabled={disabled} onClick={save}>Save all</button>
        <button disabled={disabled} onClick={discard}>Discard</button>
        <p role="status">{status}</p>
    </>;
}

export function VisitEditor({ initial }: { initial: Draft }) {
    return <CommandScope><Editors key={String(initial.visitId)} initial={initial} /></CommandScope>;
}
```

For one Save/Discard bar, register all editors in the same nearest scope. Dirty tracking, sequential execution and discard cover only its directly registered commands. Only aggregated failures and exceptions include child scopes; coordinate separate scopes explicitly if they must save together. After reverting, pass each editor’s restored values through its setter to refresh its inputs.

Use `setHasChanges` and `setIsPerforming` on the scope if its parent needs dirty and busy indicators. `onSuccess` signals one command’s success, not a successful batch. A later failure does not undo earlier saves.

## Outside React

```ts
const command = new ScheduleVisit();
command.siteId = siteId;
command.scheduledFor = date;
const result = await command.execute();
```

A constructed command uses the global configuration only; it does not receive the provider's `httpHeadersCallback` or register with a scope. Prefer the hook inside components.

`execute()` does not throw on a network failure or an unreadable response: it returns a result with `hasExceptions` true and `isRetryable` false, so handle those by branching on the result flags. The server may already have run the command in that case; resend only a command that is safe to repeat. The call can still reject on an unexpected error, such as a headers callback that throws, so keep a `catch` for that, as in the React example above.

- `command.onPropertyChanged(property => ..., this)` notifies when a command property is assigned, for code that must react to edits without React state.
- `IdentityProvider` from `@cratis/arc/identity` is the non-React identity access: `await IdentityProvider.getCurrent()` (cached), `IdentityProvider.refresh()` and, at sign-out, `IdentityProvider.clearCache()`.

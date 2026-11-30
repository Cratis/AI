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

The `reason` of a finding is one of `rule`, `concurrencyViolation`, `constraintViolation`, `validatorFailed`, `dependencyUnavailable`, `malformedRequest` or `frameworkFailure`; `reasonDetail` narrows it. Use them to select application-approved copy. Exception messages and stack traces are diagnostics.

The result also chains callbacks for simple cases:

```ts
(await command.execute())
    .onSuccess(() => setStatus('Visit scheduled.'))
    .onValidationFailure(findings => showFieldErrors(findings))
    .onUnauthorized(() => setStatus('You are not allowed to schedule visits.'))
    .onException(() => setStatus('The visit could not be scheduled.'));
```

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

## Aggregate a section with CommandScope

```tsx
import { useState } from 'react';
import { CommandScope, useCommandScope } from '@cratis/arc.react/commands';

const SaveBar = () => {
    const scope = useCommandScope();
    return <>
        <button disabled={!scope.hasChanges || scope.isPerforming} onClick={() => scope.execute()}>Save all</button>
        <button disabled={!scope.hasChanges} onClick={() => scope.revertChanges()}>Discard</button>
    </>;
};

export function VisitEditor() {
    const [dirty, setDirty] = useState(false);
    return (
        <CommandScope setHasChanges={setDirty} onSuccess={() => setDirty(false)}>
            <SaveBar />
            <VisitTitleEditor />
            <VisitNotesEditor />
        </CommandScope>
    );
}
```

Commands created with `use()` register with the nearest scope; nested scopes report to their parent. `scope.execute()` runs every command with changes and returns their results.

## Outside React

```ts
const command = new ScheduleVisit();
command.siteId = siteId;
command.scheduledFor = date;
const result = await command.execute();
```

A constructed command uses the global configuration only; it does not receive the provider's `httpHeadersCallback` or register with a scope. Prefer the hook inside components.

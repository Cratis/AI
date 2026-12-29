# Operation history and undo/redo in React

The package is `@cratis/choreography`; the hooks are in `@cratis/choreography/react`. The backend maps the three routes (see the C# reference in this skill when the backend is in this repository).

## Create the client

```ts
import { OperationHistoryClient, createHttpTransport } from '@cratis/choreography';

export const operations = new OperationHistoryClient(createHttpTransport({
    baseUrl: '/api/operations',
    headers: () => ({ Authorization: `Bearer ${getToken()}` })
}));
```

Create one client for the application. Any object implementing `OperationHistoryTransport` works in place of the HTTP transport; implement its optional `subscribe` when the application has a push channel, and the hooks re-read when it fires.

## Show the history and undo or redo

```tsx
import { OperationOutcomeKind } from '@cratis/choreography';
import { useOperationHistory, useRedo, useUndo } from '@cratis/choreography/react';
import { operations } from './operations';

export const HistoryControls = ({ scope, actor }: { scope: string; actor: string }) => {
    const history = useOperationHistory({ client: operations, scope, actor });
    const undo = useUndo({ client: operations, scope, actor });
    const redo = useRedo({ client: operations, scope, actor });

    return (
        <>
            <button disabled={!history.canUndo || undo.isPending} onClick={undo.execute}>Undo</button>
            <button disabled={!history.canRedo || redo.isPending} onClick={redo.execute}>Redo</button>
            {history.nextUndo?.blockedReason && <p>{history.nextUndo.blockedReason}</p>}
            {undo.outcome?.kind === OperationOutcomeKind.blocked && <p>{undo.outcome.reason}</p>}
            {undo.error && <p>{undo.error.message}</p>}
        </>
    );
};
```

Word the labels through the application's localization; the literals above are only for the sample.

- `useOperationHistory` returns `items` (oldest first), `isLoading`, `isRefreshing`, `error`, `nextUndo`, `nextRedo`, `canUndo` and `canRedo`. Options: `pollIntervalInMilliseconds` and `enabled`. A failed refresh keeps the previous items, and a response that arrives after the scope or actor changed is ignored.
- `useUndo` and `useRedo` return `execute`, `isPending`, `outcome`, `error` and `reset`, and take an optional `onOutcome`. A blocked request is an `outcome`; `error` is only for a request that could not complete.
- After an undo or redo through the same client, mounted history hooks for that scope and actor re-read. After a forward operation made through your own commands, call `operations.notifyChanged(scope, actor)`, or set `pollIntervalInMilliseconds`.

The hooks key their state by scope and actor, and the client sends both; the server must still decide the actor from the signed-in user. `eventSequenceNumbers` on an item are references for display and linking only.

# Presence in React

The package is `@cratis/choreography`. `@cratis/choreography/collaboration` holds the client, the shared store, the types and the geometry helpers, without React; `@cratis/choreography/collaboration/react` holds the hooks and components.

Import the stylesheet once, where the application starts:

```ts
import '@cratis/choreography/collaboration/collaboration.css';
```

## Send the pointer and draw the cursors

```tsx
import { useRef } from 'react';
import type { CanvasTransform } from '@cratis/choreography/collaboration';
import { CollaboratorCursors, useCanvasPresence } from '@cratis/choreography/collaboration/react';

const area = 'board';

export const Board = ({ room, surfaceId }: { room: string; surfaceId: string }) => {
    const surfaceRef = useRef<HTMLDivElement>(null);
    const transformRef = useRef<CanvasTransform>({ zoom: 1, pan: { x: 0, y: 0 } });
    const { handlePointerMove, handleTransformChange } = useCanvasPresence({ room, area, surfaceId, transformRef, surfaceRef });

    // Call handleTransformChange wherever the canvas pans or zooms.
    return (
        <div ref={surfaceRef} style={{ position: 'relative', overflow: 'hidden' }} onPointerMove={handlePointerMove}>
            {/* the canvas */}
            <CollaboratorCursors room={room} area={area} surfaceId={surfaceId} transformRef={transformRef} />
        </div>
    );
};
```

- `transformRef.current` is `{ zoom, pan: { x, y } }`, with `screen = content * zoom + pan`. It is read inside the cursors' own animation frame, so panning never re-renders the board.
- `transformActivity` (optional) is an object with `subscribe(listener): () => void` that the canvas calls on every pan or zoom, so cursors follow at once.
- `layerProps` puts attributes on every cursor's arrow and pill; `renderAvatar(subject, size)` draws a real avatar (the subject has `userId`, `displayName`, `color` and `hasAvatar`); `className` styles the overlay.
- The overlay fills its nearest positioned ancestor. Collaborators off screen park at the nearest edge with an arrow pointing to them; idle ones are dimmed.

## Show who is here

```tsx
import { CollaborationIndicator } from '@cratis/choreography/collaboration/react';

// areaLabels and labels hold strings already worded through the application's localization.
<CollaborationIndicator room={room} areaLabels={areaLabels} labels={indicatorLabels} />
```

The default strings are English: pass every string through the application's localization with `labels` (`title`, `onlyYou`, `idle`, `tabs`, `ownTabs`, `reconnecting`, `collaborators`; the last three receive `{count}`). `renderTrigger({ toggle, isOpen, title, connectionState, count })` draws your own toolbar button; `panelAlignment` is `end` (default) or `start`. The panel is positioned under the indicator's container, so give it a container that does not clip its overflow. While reconnecting, the container carries `collaboration-indicator--reconnecting`.

`CollaborationReconnectIndicator` takes `state` (a connection state) and `label`, the message announced while reconnecting.

## Read the state yourself

```ts
import { useCollaborators, useOwnOtherTabs, useCollaborationConnectionState } from '@cratis/choreography/collaboration/react';

const collaborators = useCollaborators(room);           // other people's sessions
const ownOtherTabs = useOwnOtherTabs(room);             // the signed-in user's other tabs
const connection = useCollaborationConnectionState(room);
```

Pass `undefined` as the room while it is not known. `groupCollaborators` from `@cratis/choreography/collaboration` turns sessions into one entry per person.

## Connect without React, or elsewhere

```ts
import { acquireCollaboration, releaseCollaboration } from '@cratis/choreography/collaboration';

const client = acquireCollaboration(room, { path: '/live/presence' });
// ...
releaseCollaboration(client);
```

`acquireCollaboration` is reference counted: every caller asking for the same room shares one socket, which closes when the last caller releases it. Options are `path`, `buildUrl({ room, sessionId, color })` and `color`; hooks and components accept the same `options`. Without React, `contentPointOf(screen, transform)` maps a point into content space, `reportCanvasPresence(client, screen, transform, area, surfaceId)` sends it, `client.sendPresence(x, y, area, surfaceId)` is throttled to about 30 sends a second, and `client.leaveArea()` hides the cursor.

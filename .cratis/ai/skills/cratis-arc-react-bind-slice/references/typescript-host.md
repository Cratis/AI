# Arc React host setup

## Contents

- Packages and compiler settings
- Entry point
- Provider order
- Request configuration
- Observable query transport
- Startup globals
- Slice and application context

Names such as `App`, `fleet` and the header values are illustrative; use the application's own.

## Packages and compiler settings

Install `@cratis/arc`, `@cratis/arc.react`, `@cratis/fundamentals`, `reflect-metadata`, `react` and `react-dom`. Keep `@cratis/arc` and `@cratis/arc.react` on the same release so one runtime is shared.

Generated proxies and models use decorators. In `tsconfig.json`:

```json
{
    "compilerOptions": {
        "experimentalDecorators": true,
        "emitDecoratorMetadata": true
    }
}
```

Vite's default transform does not emit decorator metadata. Add `@cratis/arc.vite` as a development dependency when classes rely on constructor injection or typed parameters (view models):

```ts
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import { EmitMetadataPlugin } from '@cratis/arc.vite';

export default defineConfig({
    plugins: [react(), EmitMetadataPlugin()]
});
```

The plugin processes `.ts` files; keep decorated classes out of `.tsx`, or pass `EmitMetadataPlugin({ fileRegEx: /\.tsx?$/ })`.

## Entry point

The metadata polyfill is the first import, before any module that declares decorated classes.

```tsx
import 'reflect-metadata';
import { createRoot } from 'react-dom/client';
import { Arc } from '@cratis/arc.react';
import { App } from './App';

createRoot(document.getElementById('root')!).render(
    <Arc>
        <App />
    </Arc>
);
```

## Provider order

`<Arc>` is outermost. Add only the providers the application uses, in this order:

```tsx
<Arc>
    <CratisComponentsProvider>   {/* @cratis/components */}
        <MVVM>                   {/* @cratis/arc.react.mvvm */}
            <BrowserRouter>      {/* react-router-dom */}
                <App />
            </BrowserRouter>
        </MVVM>
    </CratisComponentsProvider>
</Arc>
```

## Request configuration

```tsx
<Arc
    microservice="fleet"
    apiBasePath="/portal"
    httpHeadersCallback={() => ({ 'Accept-Language': navigator.language })}>
    <App />
</Arc>
```

- `microservice`: only when the backend consists of named services.
- `apiBasePath`: only when the deployment adds a prefix in front of the generated routes. Client-side routing has its own base in the router.
- `origin`: only for a backend on a different origin.
- `httpHeadersCallback`: called as each request is sent, so new credentials apply to the next request. Keep the function stable (define it outside the component or memoize it).

Which requests carry those headers depends on the observable transport:

| Request | Carries `httpHeadersCallback` headers |
| --- | --- |
| Snapshot queries, commands, command validation, the identity request | Yes |
| Polling | Yes, on every poll |
| Server-sent events through the hub | Only the subscribe and unsubscribe calls; the event stream itself has none |
| Direct server-sent events, and every WebSocket (hub or direct) | No |

So a live query behind header-based authentication needs cookie authentication, an `eventSourceFactory` that adds credentials (server-sent events), or Polling. Cached results and open connections keep the old caller after credentials change; see Sign-in, sign-out and account switch in Identity and availability.

## Observable query transport

Server-sent events through a shared hub is the default and needs no configuration. Change it only for a reason:

```tsx
import { ObservableQueryTransferMode } from '@cratis/arc';
import { QueryTransportMethod } from '@cratis/arc/queries';

<Arc
    queryTransportMethod={QueryTransportMethod.WebSocket}
    queryConnectionCount={2}
    observableQueryTransferMode={ObservableQueryTransferMode.Full}
    queryCacheRetentionMs={0}>
    <App />
</Arc>
```

| Prop | Choose a non-default value when |
| --- | --- |
| `queryTransportMethod` | `WebSocket` when the infrastructure handles it better than server-sent events; `Polling` when something cuts long-lived connections or the backend should scale to zero. Polling updates lag by the interval. |
| `queryConnectionCount` | Many concurrent live queries saturate one hub connection (server-sent events cap at four). |
| `queryDirectMode` | Each query must use its own endpoint instead of the hub: a direct server-sent-events stream with the default transport, a direct WebSocket with `WebSocket`. Polling is always per query. |
| `observableQueryTransferMode` | A consumer needs whole collections on every update (for example suspending observable collections). |
| `queryCacheRetentionMs` | Cached data must be dropped immediately on unmount (`0`) or kept longer than the default. |
| `eventSourceFactory` | The runtime has no global server-sent-events client, or the stream needs credentials the default client cannot send. |

A development proxy must forward the hub endpoints as well as the API routes, including upgrade and streaming support.

## Startup globals

Set these on `Globals` before the first render, next to the polyfill import:

```ts
import { Globals } from '@cratis/arc';
import { QueryHttpMethod, lengthBasedQueryHttpMethod } from '@cratis/arc/queries';

Globals.queryPollingOptions = { ...Globals.queryPollingOptions, intervalMs: 10_000 };
Globals.queryHttpMethod = QueryHttpMethod.Query;
// or, to keep short queries on GET and switch only long URLs:
Globals.queryHttpMethodResolver = lengthBasedQueryHttpMethod({ threshold: 1500 });
```

- **Polling timing** (`queryPollingOptions`): `intervalMs`, `minIntervalMs`, `maxIntervalMs`, `backoffMultiplier`, `jitterRatio`. An observable query instance used outside the hooks overrides them with `setPollingOptions({ intervalMs })` before it subscribes.
- **Snapshot-query HTTP method**: a method the generator emitted on the proxy wins, then `queryHttpMethodResolver`, then `queryHttpMethod` (`Get` unless set). `Query` keeps arguments out of URLs and never falls back. `Auto` tries QUERY and retries as GET when the server refuses it, so use it only when arguments are safe in a URL. `lengthBasedQueryHttpMethod` switches above a URL length (2000 characters unless `threshold` is given) to `whenLong` (`Auto` unless given). `resetQueryHttpMethodResolution()` forgets what `Auto` learned, after a network change or between tests.

## Slice and application context

```tsx
import { useSliceContext } from '@cratis/arc.react/slices';
import { useApplicationContext } from '@cratis/arc.react/applicationContext';
```

`useSliceContext()` tells a component which module, feature and slice it renders in. `useApplicationContext()` lets shared chrome (a feedback button, a help link) read what the user is currently viewing. Set `sliceMarkers` on `<Arc>` to also expose slice boundaries as DOM attributes for tooling.

- **Explicit slice scope**, when proxies carry no slice location (see Generated metadata) or a hand-written component needs one: `<Slice module="Fleet" feature="Vehicles" slice="Registration">`, or `withSliceLocation(Component, location)`. `useRegisterSliceLocation(location)` registers a location from a custom hook.
- **Folder-derived slice scope**: `SliceLocationPlugin()` from `@cratis/arc.vite/slices` wraps exported `.tsx` and `.jsx` components in slice folders at build time. Map folders with `roots` or `segmentsToSkip`; leave shared folders out with `exclude`.
- **Store access**: `useApplicationContextStore()` returns the store `<Arc>` provides (undefined outside it), for code that subscribes to it directly. `useRegisterScope(scope)` registers a hand-built slice scope in the current page or dialog layer; `Slice` and `withSliceLocation` already do this.

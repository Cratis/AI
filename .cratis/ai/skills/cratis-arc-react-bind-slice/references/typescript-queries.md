# Query hooks in React

## Contents

- Live list with the full state order
- Snapshot query with arguments and refresh
- Conditional query
- Changing arguments, page or sort
- Sorting
- Paging
- Suspense
- Change stream
- One busy flag for several queries
- When the live connection drops

The examples use an illustrative visit-scheduling slice: `AllVisits` (observable collection), `VisitsForSite` (snapshot collection taking `{ siteId }`), `VisitDetails` (observable single item). Replace them with the application's own proxies and import each from the module the generator emitted (`./proxies` below stands for that module).

## Live list with the full state order

```tsx
import { AllVisits } from './proxies';

export function VisitList() {
    const [visits] = AllVisits.use();

    if (!visits.isAuthorized) return <p>You do not have access to visits.</p>;
    if (!visits.isValid) return <p>The request was not valid.</p>;
    if (visits.hasExceptions) return <p>Visits could not be loaded.</p>;
    if (visits.isPerforming || !visits.isReady) return <p>Loading visits…</p>;
    if (!visits.isSuccess) return <p>Visits could not be loaded.</p>;
    if (!visits.hasData) return <p>No visits are scheduled.</p>;

    return <ul>{visits.data.map(visit => <li key={visit.id.toString()}>{visit.title}</li>)}</ul>;
}
```

A single-item observable query returns `[result]` and `result.data` is the item.

For a Node backend, see `cratis-arc-expose-query` (`references/typescript.md`) for publishing a collection with `BehaviorSubject`. The observable proxy receives updates without polling.

## Snapshot query with arguments and refresh

```tsx
const [visits, perform] = VisitsForSite.use({ siteId });

<button onClick={() => perform()}>Refresh</button>
```

`perform(args?)` re-runs the request, optionally with new arguments. Changing the `args` passed to `use` also re-runs it. Each enabled mount of a snapshot query sends its own request (two components, two requests); the shared cache entry only supplies the last successful result to show while that request runs. A request started while another is still in flight on the same entry replaces it, and both waiting hooks get the replacing result. Otherwise `perform()` updates only the hook it came from: another component using the same query and arguments keeps its old result. Give the data one owner and pass the result and `perform` down, or use an observable query.

## Conditional query

```tsx
const hasSite = siteId !== undefined;
const [visits] = VisitsForSite.when(hasSite).use({ siteId: siteId! });

if (!hasSite) return <p>Choose a site.</p>;
```

The hook is still called on every render; the request and subscription start only while the condition is true. `when` offers `use`, `useWithPaging`, `useSuspense` and `useSuspenseWithPaging`. `useChangeStream` has no conditional form.

The condition only stops the hook from running the query by itself. The `perform` the hook returns still sends a request when it is called, so guard manual execution with the same condition (disable the refresh button, or return early).

## Changing arguments, page or sort

Every distinct combination of arguments, page, page size and sort order is its own cache entry, and for an observable query its own subscription, shared by every hook on that entry. When one of them changes, the hook switches entry in the same render:

- A hook disabled with `when` returns the default value as an empty, ready result and starts nothing by itself (a manual `perform()` still sends a request): branch on the condition before the result (see Conditional query).
- A query with a required argument missing sends no request and opens no subscription until the argument is set.
- An entry still in the cache shows its result at once, and an observable hook joins the subscription the entry already has.
- Otherwise the result is the query's default value with `isReady` false and `isPerforming` true. The previous rows are never carried over, so the state order above shows the loading branch; do not keep the old rows in component state to hide it.

**Filter typed by the user:** hold the input value in component state, debounce it, and pass the debounced value as the query argument. Each new value passed straight through is another entry with its own request or subscription; only a value whose entry is still cached is reused.

```tsx
const [text, setText] = useState('');
const [filter, setFilter] = useState('');

useEffect(() => {
    const timer = setTimeout(() => setFilter(text), 300);
    return () => clearTimeout(timer);
}, [text]);

const [visits] = VisitsMatching.use({ filter });
```

`VisitsMatching` is an illustrative observable query whose `filter` argument is optional; the delay is the application's choice. An empty string counts as missing for a required argument, and a query with a missing required argument is not sent, so an empty filter only lists everything when the backend declares the argument optional.

## Sorting

```tsx
const [visits, setSorting] = AllVisits.use(AllVisits.sortBy.scheduledFor.ascending);

<button onClick={() => setSorting(AllVisits.sortBy.title.descending)}>Sort by title</button>
```

The setter takes one `Sorting`, not a field and direction separately. For a dynamic field, import `Sorting` and `SortDirection` from `@cratis/arc/queries` and `await setSorting(new Sorting(field, SortDirection.descending))`; `Sorting.none` clears it.

For a query with parameters, sorting is the second argument: `VisitsForSite.use({ siteId }, VisitsForSite.sortBy.scheduledFor.ascending)`. Sorting is applied by the server before paging.

## Paging

```tsx
const [visits, setSorting, setPage, setPageSize] = AllVisits.useWithPaging(25);
const { page, totalPages, totalItems } = visits.paging;

<button disabled={page === 0} onClick={() => setPage(page - 1)}>Previous</button>
<span>{page + 1} of {totalPages} ({totalItems} visits)</span>
<button disabled={page + 1 >= totalPages} onClick={() => setPage(page + 1)}>Next</button>
```

A snapshot query returns `[result, perform, setSorting, setPage, setPageSize]`. Pages are zero-based.

## Suspense

Use suspending hooks for snapshot queries and single items.

```tsx
import { QueryBoundary } from '@cratis/arc.react/queries';
import { VisitsForSite } from './proxies';

function SiteVisits({ siteId }: { siteId: string }) {
    const [visits] = VisitsForSite.useSuspense({ siteId });
    if (!visits.isValid) return <p>Check the site and try again.</p>;
    if (!visits.isSuccess) return <p>Visits could not be loaded.</p>;
    if (!visits.hasData) return <p>No visits.</p>;
    return <ul>{visits.data.map(visit => <li key={visit.id.toString()}>{visit.title}</li>)}</ul>;
}

export const SiteVisitsPanel = ({ siteId }: { siteId: string }) => (
    <QueryBoundary
        loadingFallback={<p>Loading visits…</p>}
        onError={({ isQueryUnauthorized }) => isQueryUnauthorized
            ? <p>You do not have access to visits.</p>
            : <p>Visits could not be loaded.</p>}>
        <SiteVisits siteId={siteId} />
    </QueryBoundary>
);
```

Thrown failures (exceptions, unauthorized) reach the boundary; invalid and other unsuccessful results are returned, so the component still branches on `isValid` and `isSuccess`. `reset()` only resets the boundary and replays the cached failure, so offer retry with the ordinary hooks and their `perform()` instead. With an application-owned `<Suspense>`, use `QueryErrorBoundary` (same `onError` and `fallback` props) for the failure half.

Suspending hooks keep their own caches, outside the retention window and query scopes; `perform` clears the cached result. Tests call `clearSuspenseQueryCache()` and `clearSuspenseObservableQueryCache()` in teardown.

## Change stream

```tsx
import { useEffect } from 'react';
import { AllVisits } from './proxies';

export function VisitMarkers({ layer }: { layer: MarkerLayer }) {
    const changes = AllVisits.useChangeStream(visit => visit.id.toString());   // a ChangeSet: added, replaced, removed

    useEffect(() => {
        changes.added.forEach(visit => layer.add(visit.id.toString(), visit.location));
        changes.replaced.forEach(visit => layer.move(visit.id.toString(), visit.location));
        changes.removed.forEach(visit => layer.remove(visit.id.toString()));
    }, [changes]);

    return null;
}
```

For a query with parameters the arguments come first: `VisitsForSite`-style observable queries use `useChangeStream({ siteId }, visit => visit.id.toString())`. A change set the server provides wins, even for the hook's first result and on a Full-mode host. Without one, the first result (which an already-warm cache can supply) and every Full-mode result list all current items under `added`; later Delta results are diffed against the previous one. A diff compares membership and content, not order, so a reorder alone reports nothing, and new arguments or a new sort can list items under `removed` that merely left the result, with no domain deletion. Use the stream to keep an external collection's members in sync (`MarkerLayer` stands for any external view), never to announce domain events; when order or Arc paging matters, use the ordinary observable result. The key selector is used only when the hook diffs two results itself. In Delta mode the .NET backend sends change sets only for items with an `Id` property; the hook takes such a change set as is (without re-diffing) and rebuilds its collection by matching items on `id`. A collection whose items have no `Id`, and a sorted or paged one whose order a change set cannot keep, gets full snapshots instead, which the hook diffs with the key selector.

## One busy flag for several queries

```tsx
import { useState } from 'react';
import { QueryScope } from '@cratis/arc.react/queries';

export function VisitsScreen() {
    const [busy, setBusy] = useState(false);
    return (
        <section aria-busy={busy}>
            {busy && <p role="status">Loading…</p>}
            <QueryScope setIsPerforming={setBusy}>
                <VisitSummary />
                <VisitList />
            </QueryScope>
        </section>
    );
}
```

Inside the scope, `useQueryScope()` returns the same aggregated `isPerforming`.

## When the live connection drops

Arc reconnects on its own and re-subscribes the mounted queries; a screen needs no code for it. The schedule depends on the transport:

- **WebSocket connections and the shared server-sent-events stream:** the first retry comes after one second and each further retry waits half a second longer, up to ten seconds. A successful connection resets the count. After 100 failed attempts in a row Arc stops retrying that connection. Open it again with `reconnectQueries()` from the Arc context or a page reload. A query that subscribes on a shared connection afterwards also reopens it; do not rely on that.
- **A direct server-sent-events stream:** the browser's `EventSource` reconnects by its own rules; Arc applies no schedule and no attempt limit.
- **Polling:** there is no connection to restore; failed polls back off within the configured polling options and continue.

When updates stop arriving, diagnose with `cratis-arc-diagnose-live-query` (where installed).

# Identity and availability in React

## Contents

- Read the current user
- Typed identity details
- Gate by role
- Sign-in, sign-out and account switch
- Behind Cratis AuthProxy
- Outside React
- Availability

Role names, detail properties and proxies are illustrative. Client-side checks only hide what the server would refuse; the server authorizes every query and command.

## Read the current user

```tsx
import { useIdentity } from '@cratis/arc.react/identity';

export function UserBadge() {
    const identity = useIdentity();
    if (identity.isLoading) return <span>…</span>;
    if (!identity.isSet) return <span>Not signed in</span>;
    return <span>{identity.name}{identity.isInRole('Planner') && ' (planner)'}</span>;
}
```

The identity exposes `id`, `name`, `roles`, `details`, `isSet`, `isLoading`, `isInRole(role)`, `refresh()` and `clearIdentity()`. Keep the loading branch: deciding access from a not-yet-loaded identity flashes the wrong UI. What the not-signed-in branch offers depends on what signs the user in: the application's own sign-in screen, or nothing at all behind Cratis AuthProxy (below).

## Typed identity details

Import the generated details class when the backend exposes one; it already carries the field metadata. Only define a local class with `@field` from `@cratis/fundamentals` on each property when no generated class exists. Register the constructor on the host; the generic argument alone does not configure deserialization.

```tsx
import { Arc } from '@cratis/arc.react';
import { useIdentity } from '@cratis/arc.react/identity';
import { StaffDetails } from './proxies';

function Region() {
    const identity = useIdentity<StaffDetails>();
    return <span>{identity.isSet && identity.details?.region}</span>;
}

export const App = () => <Arc detailsType={StaffDetails}><Region /></Arc>;
```

`useIdentity(StaffDetails)` deserializes for one consumer instead; `useIdentity(StaffDetails, defaults)` supplies details to use while no identity is set. Only `@field`-decorated properties are populated.

## Gate by role

```tsx
import { RequireRole } from '@cratis/arc.react/identity';

<RequireRole roles={['Planner', 'Dispatcher']} whileLoading={<Spinner />} forbidden={<p>Planners only.</p>}>
    <ScheduleButton />
</RequireRole>

<RequireRole<StaffDetails> allow={details => details?.region === 'north'}>
    <NorthRegionPanel />
</RequireRole>
```

`roles` passes when the user has any of them; `allow` is a predicate over the details and identity. When both are given, both must pass. With neither, everyone is denied; `allow={() => true}` admits any signed-in user whose identity carries details.

## Sign-in, sign-out and account switch

Request headers are read per request, but three things still belong to the previous caller after credentials change: the identity, cached query results (ordinary and Suspense), and open live connections. Clearing or refreshing the identity touches only the first; `reconnectQueries()` handles the other two.

```tsx
import { useContext } from 'react';
import { ArcContext } from '@cratis/arc.react';
import { useIdentity } from '@cratis/arc.react/identity';

const arc = useContext(ArcContext);
const identity = useIdentity();

const afterSignIn = async () => {          // the new session cookie or token is already in place
    await identity.refresh();
    arc.reconnectQueries();
};

const afterSignOut = () => {               // the session is already ended
    identity.clearIdentity();
    arc.reconnectQueries();
};
```

1. Change the credentials first: complete sign-in, end the session, or install the new token where `httpHeadersCallback` reads it.
2. Update the identity: `refresh()` after a sign-in or a backend change to roles or details (`isLoading` is true until it completes); `clearIdentity()` after a sign-out. `clearIdentity()` only resets the local identity to anonymous; it neither ends the session nor touches queries.
3. Call `reconnectQueries()` before caller-scoped data renders. It drops every cached result, closes the shared live connections and re-runs mounted queries with the current credentials. It does not keep cached results.
4. Arc resets no state in components that stay mounted: view models, drafts and command values stay. Two things do discard state: `RequireRole` replaces its children, unmounting them and their local state, with `whileLoading` while `refresh()` runs and with `forbidden` after `clearIdentity()`; and `refresh()` can reload the page (below). For an account switch, or when state may hold the previous caller's data, a full page load is the conservative default; it also suits a sign-out that redirects to a sign-in page.

While `refresh()` runs, the current identity stays in place and `isLoading` is true. Then:

- **Resolved:** the result, set or unset, replaces the identity and every `useIdentity` consumer re-renders. A 401, 403, 500 or other unsuccessful answer resolves to an unset identity. A 404 (no identity endpoint) falls back to a readable legacy identity cookie, so it can still resolve to a set identity.
- **Reloaded:** when the result is unset and the identity whose `refresh` you called was set, the provider also reloads the page so the host can redirect to sign-in. The promise still resolves, with the unset identity. Call `refresh()` on the current `useIdentity()` value.
- **Rejected:** a network error, or a response that could not be read even though the request succeeded: no reload, the provider's current identity stays, `isLoading` returns to false and the promise rejects. Catch it and decide what to show.

## Behind Cratis AuthProxy

When Cratis AuthProxy fronts the application (`cratis-authproxy-configure` where installed), the proxy owns sign-in, sign-out and tenant selection; the application has no login route and no login screen.

- **Sign-in.** An unset identity is not proof that the proxy refused the caller: any unsuccessful identity request resolves to unset as well (see Resolved above). Show the not-signed-in element and let the proxy decide on the next page navigation. A page navigation to a protected path starts sign-in; a background request such as `fetch` is refused with a status code instead and never shows a sign-in page. Never link to an application `/login`.
- **Sign-out.** Navigate the whole page: `window.location.href = '/.cratis/logout'`. The proxy ends the session and returns the browser to the application root. Never call the endpoint with `fetch`, and no `clearIdentity()` or `reconnectQueries()` is needed, because the page is replaced. To land elsewhere, add `?redirect=` with either a path on the same site (starting with a single `/`) or an absolute `http` or `https` URL whose origin the proxy allows (the site the user is on always is). A missing or disallowed target falls back to the root.
- **Tenant switcher.** Offer one only when the `.cratis-tenants` cookie lists more than one tenant. Its value is a URL-encoded JSON array of `{ id, name }`; a user with a single tenant has no such cookie. Switch with a page navigation to `/.cratis/select-tenant?tenantId=<id>&returnUrl=<current path>`.

## Outside React

`IdentityProvider` from `@cratis/arc/identity` serves code with no component, such as a route guard or a startup module:

- `await IdentityProvider.getCurrent(StaffDetails)` returns the identity. A set identity is kept in memory and returned without another request. An unset identity or a failed request is not kept, so the next call asks the server again. The details class is optional.
- `await IdentityProvider.refresh(StaffDetails)` asks the server again.
- `IdentityProvider.clearCache()` forgets the cached identity after a sign-out. `clearIdentityCookie()` is deprecated and does the same; use `clearCache()`.

Inside a component, use `useIdentity()`.

## Availability

Availability decides whether a part of the application is offered to the current tenant or user at all, and changes live. It needs a backend that serves availability and proxies that carry their part; see Generated metadata in the main reference for which backends do and what to use otherwise.

```tsx
import { AvailabilityProvider, RequireAvailable, useAvailableItems, useIsAvailable } from '@cratis/arc.react/availability';
import type { AvailabilityPart } from '@cratis/arc/availability';
import { AllVisits, ScheduleVisit } from './proxies';

<Arc>
    <AvailabilityProvider>
        <App />
    </AvailabilityProvider>
</Arc>

<RequireAvailable part={AllVisits} whileLoading={<Spinner />} unavailable={<NotOffered />} suspended={<Paused />}>
    <VisitList />
</RequireAvailable>

const availability = useIsAvailable(ScheduleVisit, { siteId });
<button disabled={!availability.isKnown || !availability.isAvailable}>Schedule visit</button>

type NavEntry = { href: string; label: string; part?: AvailabilityPart };
const entries: NavEntry[] = [{ href: '/', label: 'Home' }, { href: '/visits', label: 'Visits', part: AllVisits }];
const partOf = (entry: NavEntry) => entry.part;

export const Navigation = () => {
    const links = useAvailableItems(entries, partOf);
    return <nav>{links.map(link => <a key={link.href} href={link.href}>{link.label}</a>)}</nav>;
};
```

- Availability in the client is presentation only. The server refuses every command and query for a part that is not available or suspended, whatever the client shows.
- Without the provider, everything is available. With it, nothing is reported available until the first decision arrives.
- `useIsAvailable` returns `isAvailable`, `isKnown`, `isNotAvailable`, `isSuspended` and `reason`. Treat `!isKnown` as pending, not as available. Pass the same argument values the execution will use.
- `suspended` means an operator paused the part; it lifts without a reload. Report it differently from "not offered" and from "not permitted". On a screen, show it through `RequireAvailable`'s `suspended` slot, which falls back to `unavailable` when omitted.
- `RequireAvailable` takes `args` for a part whose availability depends on argument values. `useAvailability()` returns the decision object for custom checks, with `isAvailable(part)`, `availabilityOf(part)` and `filter(items, partOf)`.
- `useAvailableItems` is the default for navigation and menus. It keeps entries without a part (return `undefined` from the selector) and drops entries whose part is not available, suspended or not yet known, so a gated link never flashes. Declare the entries and the selector outside the component, or memoize them; inline values recompute the filtered list on every render.
- A command result reports the same refusals as `isNotAvailable` and `isSuspended`.

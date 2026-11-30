# Identity and availability in React

## Contents

- Read the current user
- Typed identity details
- Gate by role
- Sign-in, sign-out and account switch
- Availability

Role names, detail properties and proxies are illustrative. Client-side checks only hide what the server would refuse; the server authorizes every query and command.

## Read the current user

```tsx
import { useIdentity } from '@cratis/arc.react/identity';

export function UserBadge() {
    const identity = useIdentity();
    if (identity.isLoading) return <span>…</span>;
    if (!identity.isSet) return <a href="/login">Sign in</a>;
    return <span>{identity.name}{identity.isInRole('Planner') && ' (planner)'}</span>;
}
```

The identity exposes `id`, `name`, `roles`, `details`, `isSet`, `isLoading`, `isInRole(role)`, `refresh()` and `clearIdentity()`. Keep the loading branch: deciding access from a not-yet-loaded identity flashes the wrong UI.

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
4. Neither step resets application state: component state, view models, drafts and command values stay. For an account switch, or when that state may hold the previous caller's data, a full page load is the conservative default; it also suits a sign-out that redirects to a sign-in page.

If `refresh()` finds that a signed-in session has ended, the provider reloads the page itself so the host can redirect to sign-in.

## Availability

Availability decides whether a part of the application is offered to the current tenant or user at all, and changes live. It needs a backend that serves availability and proxies that carry their part; see Generated metadata in the main reference for which backends do and what to use otherwise.

```tsx
import { AvailabilityProvider, RequireAvailable, useAvailableItems, useIsAvailable } from '@cratis/arc.react/availability';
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

const links = useAvailableItems(
    [{ href: '/', label: 'Home' }, { href: '/visits', label: 'Visits', part: AllVisits }],
    item => item.part);
```

- Without the provider, everything is available. With it, nothing is reported available until the first decision arrives.
- `useIsAvailable` returns `isAvailable`, `isKnown`, `isNotAvailable`, `isSuspended` and `reason`. Treat `!isKnown` as pending, not as available. Pass the same argument values the execution will use.
- `suspended` means an operator paused the part; it lifts without a reload. Report it differently from "not offered" and from "not permitted".
- `RequireAvailable` takes `args` for a part whose availability depends on argument values. `useAvailability()` returns the provider's context for custom checks.
- `useAvailableItems` filters a list (navigation, menus); return `undefined` from the selector for an ungated item.
- A command result reports the same refusals as `isNotAvailable` and `isSuspended`.

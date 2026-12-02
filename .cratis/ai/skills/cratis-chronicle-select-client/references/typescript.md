# Select the Chronicle dependency for Node

## Standalone server or worker

In the Node server's package, install `npm install @cratis/chronicle @cratis/fundamentals`. Fundamentals is a peer dependency; let the application SDK resolve its own `@cratis/chronicle.contracts` dependency. Use the SDK's ESM entry point. Names are illustrative.

```ts
import { ChronicleClient, ChronicleOptions } from '@cratis/chronicle';

const connectionString = process.env.CHRONICLE_CONNECTION_STRING;
if (!connectionString) throw new Error('Set CHRONICLE_CONNECTION_STRING');
const client = new ChronicleClient(ChronicleOptions.fromConnectionString(connectionString));
try {
    const store = await client.getEventStore('Dispatch', 'SelectionCheck');
    // Exercise the workload here, using its registered event types.
} finally {
    client.dispose();
}
```

`node --input-type=module -e "import { ChronicleClient } from '@cratis/chronicle'; console.log(ChronicleClient.name)"` checks the package without connecting. If the import fails, check `npm ls @cratis/chronicle @cratis/fundamentals` in the server package. Opening a store is not proof that a writer can append or a reactor can receive events. Check the append result or observe delivery before disposing; for a long-lived worker, dispose at shutdown.

## Existing Arc server

If Arc owns the command or query, use its experimental integration rather than constructing another client. In the Arc server install `npm install @cratis/arc.chronicle @cratis/chronicle @cratis/fundamentals rxjs` and satisfy the host's `@cratis/arc.core` and `zod` peer requirements. In the existing bootstrap, with a configured connection string:

```ts
import '@cratis/arc.chronicle';

builder.withChronicle({ connectionString, eventStore: 'Dispatch' });
```

Register before adding or discovering Chronicle artifacts. The import adds `withChronicle` to the Arc builder. It requires `eventStore` and exactly one of `connectionString` or `client`: pass `client` (an already constructed `ChronicleClient`) when the application creates and disposes the client itself, `connectionString` when Arc should own it. The host connects when an operation needs Chronicle: exercise a command that produces an event, not just server startup.

When Arc owns the server and the application is event-sourced from the start, install `npm install @cratis/platform` alone instead: it brings the Arc core, the Express adapter, the Chronicle integration, the Arc testing package and the Chronicle client. Create the builder with `CratisApplication.createBuilder()` from `@cratis/platform`, or call `builder.addCratis({ connectionString, eventStore: 'Dispatch' })` on an existing Arc builder, in place of `withChronicle`. It installs no authentication handler. Host setup is in `cratis-arc-host-application`.

## Wire inspection tool only

If the tool inspects protocol definitions and does not own application operations, install `npm install @cratis/chronicle.contracts` instead. For example, enumerate the connection service's RPCs:

```ts
import { ConnectionServiceDefinition } from '@cratis/chronicle.contracts';

console.log(Object.keys(ConnectionServiceDefinition.methods));
```

This reads generated metadata locally; no worker registers and no kernel acceptance is tested.

## Not supported in this SDK

- Browser-side application client: keep the Node SDK and kernel credentials in the service that owns the operation. For example, a browser can `fetch('/api/dispatches')` if that service exposes the query; it needs neither Chronicle package.

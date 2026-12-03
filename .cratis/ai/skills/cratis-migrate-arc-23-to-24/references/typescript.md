# Read a refused command without the removed details

Prerequisite: the application uses the Arc Chronicle integration with protected decision reads, and client code reads the `state` of a validation result on a refused command.

A command refused because a read it depended on changed arrives as a validation result with the reason `concurrencyViolation` and the detail `ReadChanged`. Its `state` holds `readModel` only. The server no longer sends `key`, `conflictingEventTypeId`, `conflictingEventType` or `conflictingEventSequenceNumber`, so code that reads them gets `undefined`; `state` is untyped, so the compiler does not report it.

```typescript
import { ValidationResultReason } from '@cratis/arc/validation';

const result = await command.execute();

const conflict = result.validationResults.find(
    (_) => _.reason === ValidationResultReason.ConcurrencyViolation && _.reasonDetail === 'ReadChanged',
);

if (conflict) {
    const readModel = conflict.state.readModel as string;
    // Keep the user's input, read fresh state and offer to submit again.
}
```

Observe, in a spec or under a debugger: pause a protected command after its server-side read and before commit, commit a competing event covered by the guard, then resume the command. The result is `ReadChanged`, the form keeps its input, and the handler reads nothing but `readModel`.

- The client showed which record or which event caused the refusal: the server does not tell any more. Show that the named read model changed, read fresh state with the queries the screen already uses, and let the user compare.
- The client chose what to reload from `key`: reload from the identity the screen already holds, such as the route parameter or the command's own properties.
- The message text is shown to users and looks different: it names the read model and the command only, without an event type or sequence number.

# Invoke across the service boundary

Python has no Arc application SDK. POST the command's JSON input to the execution route published by the owning service with the identity that service expects. Do not construct a route from a type name. Check the HTTP outcome and the result envelope's `isSuccess` before reading an optional `response`; retain `correlationId` for support. A timeout is not evidence that the command failed before committing.

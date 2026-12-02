# Diagnose a slice with the Kotlin SDK

## First result

On the Spring Boot Arc query route, a plain GET returns the current observable result if available, or `202` with `isReady: false`. Set `waitForFirstResult=true` to wait for a first emission. Set `waitForFirstResultTimeout=<positive seconds>` to shorten the server wait; the server also caps the wait by its observable and request timeouts. `408` means no first emission within that budget. A stream completing before its first result is an error, not an empty result. Check success and readiness before reading `data`.

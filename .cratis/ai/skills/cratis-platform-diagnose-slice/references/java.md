# Diagnose a slice with the Java SDK

## First result

For Java queries hosted by the Arc JVM Spring Boot integration, use the actual query route. An observable GET with no current result returns `202` with `isReady: false`. `waitForFirstResult=true` waits for an emission; `waitForFirstResultTimeout=<positive seconds>` can shorten the wait below the host's observable and request timeouts. A server wait that expires returns `408`; that is not an empty result. Check the envelope's success and readiness before inspecting `data`.

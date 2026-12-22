# Go extension backend

## Contents

- Setup
- Backend API
- Example
- Testing
- Not supported in this SDK

## Setup

- Module `github.com/Cratis/Stage/Source/Extensions/Go`, package `extension`. Set `CRATIS_STAGE_SDK` to the root of the local Stage SDK source tree, not the Go module directory. The scaffold's build and test scripts add a `replace` directive to the local Go module and run `go mod tidy`. Do not commit the local-path edit.
- Scaffold with `cratis extension new --backend go`. The contract declares `backend runtime go <version> assembly "backend/<Name>"`; Go runs in the Native tier, so the binary must match the Stage host. The build script targets your own machine; publish with, for example, `GOOS=linux GOARCH=amd64 bash scripts/publish.sh <version>`.

## Backend API

- `extension.New(name, version)` returns a chainable `*Extension`:
  - `.Ability(name, extension.Safe|Idempotent|Once, handler, outcomes...)`: `handler` is `func(ctx context.Context, call *extension.Call) (extension.Outcome, error)`.
  - `.Trigger(name)`, `.Setting(name, required)`, `.Secret(name, required)`.
  - `.HTTP(prefix, handler)`: `handler` is `func(ctx context.Context, call *extension.HTTPCall) (extension.HTTPReply, error)`.
  - `.Serve(listener)` serves on a `net.Listener`; `.NewServer(options...)` returns the `*grpc.Server` when you serve it yourself.
- `Call`: `Tenant`, `System`, `InvocationID`, `IdempotencyKey`, `Attempt`, `Deadline` (`time.Time`, zero when none), `Causation`, `Traceparent`, `Input` (JSON string), `Host`.
- `extension.Returned(output, outcome)`, `Accepted()`, `NotSent(reason)`, `Failed(reason, effectRuledOut)`. A returned error or a panic becomes failed with the effect not ruled out.
- `*Host` (`call.Host`), each taking `ctx` first and returning an `error` last:
  - `Setting(ctx, name)` / `Secret(ctx, name)` → `(value, ok, err)`; `ok` is false when not set. Reading a secret through `Setting`, a setting through `Secret`, or an undeclared name is an error.
  - `Trigger(ctx, trigger, payloadJSON, deduplicationKey)` → `TriggerResult` (`Status` is `Raised`, `UnknownTrigger`, `NotRouted` or `Refused`; `Detail`; `Raised()`). An empty key uses the invocation's idempotency key.
  - `Answer(ctx, outlet, payloadJSON, invocationID)` → status string (`Answered`, `UnknownInvocation`, `NotWaiting`, `Forbidden`, `UnknownOutlet`); an empty id answers the current invocation.
  - `Log(ctx, extension.Trace|Debug|Information|Warning|Error|Critical, message, attributes)`; `Counter(ctx, name, value, attributes)`; `Histogram(ctx, name, value, unit, attributes)`.
- `HTTPCall`: `Method`, `Path`, `Query`, `Headers` (`map[string][]string`), `Body` (`[]byte`). `HTTPReply{Status, Body, Headers}`. A returned error answers `500`. A panic in an HTTP handler is not recovered and ends the backend process, so validate the payload and `recover` in the handler.

## Example

Names are illustrative.

```go
package main

import (
    "context"
    "log"
    "net"
    "os"

    "github.com/Cratis/Stage/Source/Extensions/Go/extension"
)

func main() {
    listen := os.Getenv("STAGE_EXTENSION_LISTEN")
    if listen == "" {
        listen = "0.0.0.0:50051"
    }

    backend := extension.New("ParcelCarrier", "1.0.0").
        Setting("region", true).
        Secret("apiKey", true).
        Ability("BookPickup", extension.Idempotent, bookPickup, "NoCapacity")

    listener, err := net.Listen("tcp", listen)
    if err != nil {
        log.Fatal(err)
    }
    log.Fatal(backend.Serve(listener))
}

func bookPickup(ctx context.Context, call *extension.Call) (extension.Outcome, error) {
    apiKey, ok, err := call.Host.Secret(ctx, "apiKey")
    if err != nil {
        return extension.Outcome{}, err
    }
    if !ok {
        return extension.NotSent("No carrier API key is set."), nil
    }
    // carrier stands for your client of the outside system; pass the idempotency key so a retry cannot book twice.
    trackingNumber, booked, err := carrier.TryBook(ctx, apiKey, call.Input, call.IdempotencyKey)
    if err != nil {
        return extension.Outcome{}, err
    }
    if !booked {
        return extension.Returned("{}", "NoCapacity"), nil
    }
    return extension.Returned(`{"trackingNumber":"`+trackingNumber+`"}`, ""), nil
}
```

## Testing

Keep each ability's logic in a plain function that takes the input and setting values, and test it directly with `go test`; the handler only reads host services and maps the result to an outcome. Run `bash scripts/test.sh`.

## Not supported in this SDK

- Contract major on `Ability`: it is always the default, which is what a contract should use.
- Correlation key on `Trigger`: a trigger raised from this SDK resumes no waiting workflow run. Use a C# backend when an ability call must resume one. No SDK's HTTP route handler can raise a trigger.
- Webhook signature helper: verify with `crypto/hmac` and `crypto/sha256` over the raw body and compare with `hmac.Equal`.
- Delivery identity and attempt on `HTTPCall`: deduplicate on the provider's own event id from the payload.

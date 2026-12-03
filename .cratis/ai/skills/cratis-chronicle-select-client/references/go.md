# Select the Go dependency by workload

## Contents

- [Requirements and maturity](#requirements-and-maturity)
- [Service or worker: application client](#service-or-worker-application-client)
- [Existing Arc integration: use the host's dependency set](#existing-arc-integration-use-the-hosts-dependency-set)
- [Protocol tool: use only the required contracts package](#protocol-tool-use-only-the-required-contracts-package)
- [Not supported in this SDK](#not-supported-in-this-sdk)

## Requirements and maturity

- Requires Go 1.26 or later.
- The client has not reached a stable major release. Its API may change between releases, and a feature is supported only in the shape its reference describes, not everything the .NET client does with the same name. Say so when Go is proposed for a workload, and verify the exact operation the workload needs against the intended kernel before committing to it.

## Service or worker: application client

In the service directory containing `go.mod`, add the client and confirm the selected module:

```sh
go get github.com/cratis/chronicle.go
go list -m github.com/cratis/chronicle.go
```

Import `github.com/cratis/chronicle.go` as `chronicle`. In service startup, with `endpoint` supplied by service configuration:

```go
client, err := chronicle.NewClient(chronicle.WithConnectionString(endpoint))
if err != nil {
    return err
}
defer client.Close() // at service shutdown
if err := client.Connect(ctx); err != nil {
    return err
}
```

`NewClient` validates and freezes configuration without network I/O. TLS validation is on by default; omitted credentials select public development credentials, so supply the intended identity outside development. Build the consuming package to check imports, then verify its actual append result or observer delivery in a disposable namespace. If construction succeeds but the operation fails, check the endpoint, identity and kernel compatibility rather than changing the generated contracts.

## Existing Arc integration: use the host's dependency set

`github.com/cratis/arc.go/integrations/chronicle` is a separate module, not a package delivered by the Arc root module's tag. Check `go list -m github.com/cratis/arc.go/integrations/chronicle` in the host. Use the adapter only when the project resolves a supported integration dependency set; don't independently upgrade its Chronicle client. Otherwise use the standalone path.

In an integrated host, import `github.com/cratis/arc.go/integrations/chronicle/sdk`. Configure the shared client with `chronicle.WithAppendOriginResolver(sdk.ResolveAppendOrigin)` for Arc-originated appends. During composition, with the Arc builder and client already constructed:

```go
adapter, err := sdk.New(client, sdk.Config{Store: "dispatch"})
if err != nil {
    return err
}
if err := adapter.Install(builder); err != nil {
    return err
}
```

Start the adapter after Arc starts; close it explicitly. By default the caller still closes the client. Set `OwnClient: true` only to transfer client closure to the adapter. Don't construct a second client for the same host.

## Protocol tool: use only the required contracts package

Use the same module but import the generated service package, not the root client. For example, with `github.com/cratis/chronicle.go/contracts/eventstores` and `google.golang.org/protobuf/proto`, verify an illustrative store name survives a local round trip:

```go
want := &eventstores.EnsureEventStoreRequest{Name: "dispatch"}
b, err := proto.Marshal(want)
if err != nil {
    return err
}
var got eventstores.EnsureEventStoreRequest
if err := proto.Unmarshal(b, &got); err != nil {
    return err
}
if !proto.Equal(want, &got) {
    return errors.New("store request did not round-trip")
}
```

This uses the standard `errors` package and makes no RPC. A successful decode says nothing about authorization or whether the kernel will accept the request.

## Not supported in this SDK

- A single combined Arc and Chronicle dependency: require the client module as above and, when Arc owns the host, add the separate integration module under the conditions in Existing Arc integration above.
- A separately versioned Go contracts module: import `contracts/<service>` from the client module instead.
- Automatic Arc integration merely by importing the Chronicle client: use the explicit adapter lifecycle above. If another service owns the operation, call its application endpoint (for example, submit a dispatch command over HTTP); the caller needs neither Chronicle dependency nor kernel credentials.

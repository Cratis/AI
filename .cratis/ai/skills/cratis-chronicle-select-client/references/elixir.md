# Choose the Chronicle dependency in Mix

## Service or worker: application client

In the Mix project that owns the events, add `:cratis_chronicle` to `deps/0` in `mix.exs`, using the dependency tuple from its Hex listing. Use an Elixir toolchain satisfying the package's declared requirement. Run `mix deps.get` and `mix compile`. In `mix deps`, expect `:cratis_chronicle_contracts` as a dependency of the client; do not override it. Compilation checks dependency selection, not connectivity.

## OTP host: supervise the same client

Add this child to the existing application's supervision tree. The names are illustrative; point the connection string at the intended kernel and use a disposable namespace for the check.

```elixir
{Cratis.Chronicle.Client,
 connection_string: System.fetch_env!("CHRONICLE_CONNECTION_STRING"),
 event_store: "dispatch",
 namespace: "selection-check",
 otp_app: :dispatch}
```

`Cratis.Chronicle.Client` is both the supervisor module and the default registered name. Without connection settings it targets localhost:35000, store `"default"`, namespace `"default"`. Discovery is enabled; `otp_app:` scans that application's modules rather than relying on which modules are loaded. If Arc owns the command endpoint, place its `Cratis.Arc.Application` module **after** this child, not alongside a second Chronicle client.

For a writer, define an event in the scanned application:

```elixir
defmodule Dispatch.ParcelScanned do
  use Cratis.Chronicle.Events.EventType, id: "parcel-scanned"
  defstruct [:depot]
end
```

With the application running, check the actual append:

```elixir
{:ok, _result} = Cratis.Chronicle.append_with_result("parcel-17", %Dispatch.ParcelScanned{depot: "east"})
```

On error, inspect the rejection or connection failure before deploying. For an observer, verify that its handler receives the event; an accepted append alone does not check delivery.

## Protocol tool: contracts only

For an offline message inspector, use the Hex dependency tuple for `:cratis_chronicle_contracts` **instead of** the client. Resolve and compile as above. Test the generated message type with its wire field names:

```elixir
alias Cratis.Chronicle.Contracts.Sequences.EventType
message = %EventType{Id: "parcel-scanned", Generation: 1}
^message = EventType.decode(EventType.encode(message))
```

The match checks local encoding and decoding; it neither opens a connection nor tests kernel acceptance.

## Not supported in this SDK

- A separate combined Arc and Chronicle package: `:cratis_arc` already depends on `:cratis_chronicle`. When Arc owns the command endpoint of an event-sourced application, add `:cratis_arc` instead of declaring `:cratis_chronicle` yourself, and supervise the client child above before `Cratis.Arc.Application`; host setup is in `cratis-arc-host-application`.
- Using contracts alone as a managed application client: use the supervised client for registration and live observers.
- Running the BEAM client in a browser: if a caller does not own the operation, send the scan command to the owning service's application endpoint. Do not add either Chronicle package to that caller for this operation.

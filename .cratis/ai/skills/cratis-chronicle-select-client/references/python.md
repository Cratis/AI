# Choose the Python boundary

Python has no Chronicle application client. Nothing is published to PyPI, and there is no supported way for a Python application to connect, append, read or observe.

| Need | Use |
|---|---|
| Record, read, project, reduce or react | Not supported in this SDK. Call the HTTP API of the service that owns the operation |
| Validate or describe a `chronicle://` connection string | `cratis_chronicle`, installed from a source checkout |
| Build or decode a wire message offline | `cratis-chronicle-contracts`, a wheel attached to a Chronicle GitHub release |

Do not `pip install cratis-chronicle` from PyPI, and do not start an observer or an append path from a generated service stub.

## Default: send the intent to the owning service

Give the Python program the owning service's endpoint and identity, not the kernel's. Send the command or query over that service's API and act on its scoped response. Registration, checkpoints, redelivery and compatibility checks stay in that service.

## Parse a connection string

`cratis_chronicle` is a pre-release scaffold: it exposes `__version__` and a parser. Install it from a checkout of the Chronicle.Python repository with `python -m pip install -e .` on a Python release that satisfies the package's declared `requires-python`. The install downloads a hash-pinned contracts wheel from GitHub release assets, so it needs that network access; never remove the hash to get past a mismatch.

To validate or describe a connection string offline (accepted shape, fields, defaults and errors), see the Python reference of `cratis-chronicle-connect-application`.

## Inspect the wire contracts offline

`cratis-chronicle-contracts` holds generated protobuf messages and gRPC stubs, not an application client. It declares its own `requires-python` and brings `grpcio` and `protobuf`. Not every Chronicle release carries the wheel; use the release matching the kernel.

Pin the wheel by URL and digest. Take the digest from the release's `SHA256SUMS`, and check the source tag and commit in `provenance.json`:

```text
cratis-chronicle-contracts @ https://github.com/Cratis/Chronicle/releases/download/<tag>/<wheel-file>#sha256=<digest>
```

Import from `cratis_chronicle_contracts`: `<service>_pb2` holds messages, `<service>_pb2_grpc` holds stubs, and `protobuf_net.bcl_pb2` holds shared types such as `Guid`. Field names are PascalCase.

```python
from cratis_chronicle_contracts.eventstores_pb2 import EnsureEventStoreRequest

want = EnsureEventStoreRequest(Name="dispatch")
assert EnsureEventStoreRequest.FromString(want.SerializeToString()) == want
```

A round trip checks the contract without contacting a kernel. It does not show that a kernel accepted, stored or delivered anything.

Edge case, contributor diagnostics only: calling a kernel through a stub means supplying TLS trust, an OAuth client-credentials token and `authorization: Bearer` metadata on every call yourself, with no registration, retry or reconnect. Do that only against a disposable local kernel, never as an application path.

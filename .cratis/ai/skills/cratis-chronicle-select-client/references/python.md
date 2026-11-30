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

```python
import os

from cratis_chronicle import ConnectionStringError, parse_connection_string

try:
    options = parse_connection_string(os.environ["CHRONICLE_CONNECTION_STRING"])
except ConnectionStringError as error:
    raise SystemExit(f"Invalid Chronicle connection string: {error}")

print(options)  # the client secret is rendered as ****
```

Parsing describes the endpoint and identity only. It opens no channel and fetches no token. `ChronicleConnectionOptions.parse(text)` is the same call.

Accepted shape: `chronicle://[<client-id>:<client-secret>@]<host>[:<port>][/][?skipTlsValidation=<true|false>]`. Option names are case-insensitive.

| Field of the frozen `ChronicleConnectionOptions` | Value |
|---|---|
| `host` | Host name, IPv4 or IPv6 address; IPv6 without its brackets |
| `port` | Defaults to `DEFAULT_PORT` (`35000`) |
| `client_id`, `client_secret` | Percent-decoded. Absent credentials yield `DEVELOPMENT_CLIENT_ID` and `DEVELOPMENT_CLIENT_SECRET` |
| `tls` | Always `True` |
| `skip_tls_validation` | `True` unless `skipTlsValidation=false`; the certificate is then accepted unverified |

Behaviour to rely on:

- A string without credentials equals one naming the development credentials. Those are public values that only a development kernel accepts, so supply the deployment's identity elsewhere and pass `skipTlsValidation=false`.
- Percent-encode reserved characters in the client ID and secret, including `:` as `%3A`.
- Write an IPv6 host in brackets, such as `[::1]`.
- `str()` masks the secret and `repr()` omits it. Error messages are fixed text without the input, so they are safe to log.
- An empty `apiKey` is ignored. Every other unsupported element is rejected rather than ignored.

Every parser error derives from `ConnectionStringError`, which is a `ValueError`. A non-string argument raises `TypeError`.

| Error | Cause |
|---|---|
| `UnsupportedSchemeError` | Scheme is not `chronicle://`, including `chronicle+srv://` |
| `MissingHostError` | No host |
| `InvalidHostError` | Invalid host name, IPv6 address or zone, misplaced brackets, or more than one host |
| `InvalidPortError` | Port is not an integer from 1 to 65535 |
| `IncompleteCredentialsError` | Only one of client ID and secret, an empty one, or an unencoded `:` in the secret |
| `InvalidCredentialsEncodingError` | Credentials are not valid percent-encoded UTF-8 |
| `AmbiguousAuthenticationError` | Credentials combined with a non-empty `apiKey` |
| `UnsupportedOptionError` | Non-empty `apiKey`, any `auth`, any other query parameter, a `skipTlsValidation` that is not `true` or `false`, a path other than `/`, or a fragment |
| `MalformedConnectionStringError` | Whitespace, control or format characters, or an otherwise invalid URL |

Correct the configured string on any of these; none is transient.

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

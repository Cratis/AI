# Use a service connection from Python

There is no released Python application client. Connect to the service that owns the Chronicle operation. Check its scoped response rather than reporting a generated stub as a ready application client.

## Validate a connection string offline

The source-only `cratis_chronicle` package parses a `chronicle://` connection string without opening a connection or fetching a token. Use it instead of hand-parsing the URI.

```python
from cratis_chronicle import DEVELOPMENT_CLIENT_ID, ConnectionStringError, parse_connection_string

def check_production_uri(uri: str) -> list[str]:
    try:
        options = parse_connection_string(uri)
    except ConnectionStringError as error:
        return [f"{type(error).__name__}: {error}"]
    problems = []
    if options.client_id == DEVELOPMENT_CLIENT_ID:
        problems.append(f"{options}: development credentials; supply the deployment's identity")
    if options.skip_tls_validation:
        problems.append(f"{options}: certificate verification is off; add skipTlsValidation=false")
    return problems
```

- A string without credentials parses to the well-known development credentials. Only a development kernel accepts them, so a production check rejects them.
- `skip_tls_validation` is `True` unless the string contains `skipTlsValidation=false`, so a production check requires it to be `False`. `options.tls` is always `True`, so it says nothing about certificate verification; check `skip_tls_validation` only.
- Percent-encode reserved characters such as `:` (`%3A`) and `@` (`%40`) in the client id and secret; an unencoded `:` in the secret raises `IncompleteCredentialsError`.
- Report the parsed options or the error, never the input string: `str(options)` masks the secret and error messages do not contain it.

A successful parse does not show that a kernel is reachable or that the identity is accepted. To install the package, see the Python reference of `cratis-chronicle-select-client`.

### What the parser accepts

`parse_connection_string(text)` and `ChronicleConnectionOptions.parse(text)` are the same call. Accepted shape: `chronicle://[<client-id>:<client-secret>@]<host>[:<port>][/][?skipTlsValidation=<true|false>]`. Option names are case-insensitive.

| Field of the frozen `ChronicleConnectionOptions` | Value |
|---|---|
| `host` | Host name, IPv4 address, or IPv6 address without its brackets. The parser preserves case, a trailing dot, and Unicode or punycode spelling. Comparing `host` strings checks spelling, not DNS equivalence |
| `port` | An `int`, defaulting to `DEFAULT_PORT` (`35000`). Leading zeros are accepted and dropped: `:035000` gives `35000` |
| `client_id`, `client_secret` | Percent-decoded. Absent credentials yield `DEVELOPMENT_CLIENT_ID` and `DEVELOPMENT_CLIENT_SECRET` |
| `tls` | Always `True` |
| `skip_tls_validation` | `True` unless `skipTlsValidation=false`; the certificate is then accepted unverified |

- An IPv6 host must be bracketed, such as `[::1]:35000`; an unbracketed IPv6 address raises `InvalidHostError`. A zone may be written raw or encoded: `[fe80::1%eth0]` and `[fe80::1%25eth0]` both give the host `fe80::1%eth0`.
- An empty `apiKey` is treated as absent. Every other unsupported element, such as `chronicle+srv://`, more than one host, a non-empty `apiKey` or any `auth`, is rejected, never silently ignored.
- `str()` masks the secret and `repr()` omits it. Error messages are fixed text without the input, so they are safe to log.

### Rejected input

Every parser error derives from `ConnectionStringError`, which is a `ValueError`; a non-string argument raises `TypeError`. Classify a failure by catching the subclass by type, never by matching message text.

| Error | Cause |
|---|---|
| `UnsupportedSchemeError` | Scheme is not `chronicle://`, including `chronicle+srv://` |
| `MissingHostError` | No host |
| `InvalidHostError` | Invalid host name, IPv6 address or zone, an unbracketed IPv6 address, misplaced brackets, or more than one host |
| `InvalidPortError` | Port is not an integer from 1 to 65535 |
| `IncompleteCredentialsError` | Only one of client ID and secret, an empty one, or an unencoded `:` in the secret |
| `InvalidCredentialsEncodingError` | Credentials are not valid percent-encoded UTF-8 |
| `AmbiguousAuthenticationError` | Client credentials combined with a non-empty `apiKey` |
| `UnsupportedOptionError` | A non-empty `apiKey` without credentials, any `auth`, any other query parameter, a `skipTlsValidation` that is not `true` or `false`, a path other than `/`, or a fragment |
| `MalformedConnectionStringError` | Whitespace, control, format or unassigned characters, or an otherwise invalid URL |

Correct the configured string on any of these; none is transient.

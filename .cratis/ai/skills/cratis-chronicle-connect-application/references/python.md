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

The fields, defaults and error types are listed in the Python reference of `cratis-chronicle-select-client`.

A successful parse does not show that a kernel is reachable or that the identity is accepted.

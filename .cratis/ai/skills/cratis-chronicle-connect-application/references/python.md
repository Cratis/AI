# Use a service connection from Python

There is no released Python application client. Connect to the service that owns the Chronicle operation. Check its scoped response rather than reporting a generated stub as a ready application client.

The source-only `cratis_chronicle` package can validate a `chronicle://` connection string with `parse_connection_string`, which returns typed options and opens no connection. A parsed string does not show that a kernel is reachable or that the identity is accepted.

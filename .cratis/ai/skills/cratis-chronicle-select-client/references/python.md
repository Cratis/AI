# Choose the Python protocol boundary

Not supported in this SDK: application-level appends and observers. Send the command or query to the service that owns the operation. Do not start a Python observer from a generated service stub.

For offline protocol inspection, `cratis-chronicle-contracts` supplies generated protobuf messages and gRPC stubs, not an application client. Obtain the matching Chronicle release wheel, check its digest against `SHA256SUMS` and its origin against `provenance.json`, then install the verified wheel. Serializing and decoding a message checks the contract without contacting the kernel.

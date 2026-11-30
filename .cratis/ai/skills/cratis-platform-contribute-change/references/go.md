# Contribute to the Go SDKs

## Entry checks

Run `go build ./...`, `go test -race ./...`, `golangci-lint run`, `go vet ./...` and `govulncheck ./...` in each affected module. The root `./...` excludes nested modules; also check each affected module with `GOWORK=off` to prove independent consumption. Both SDKs use `minor` for a breaking change, with migration notes.

- **Chronicle.Go** owns the client and its wire bindings, not kernel internals. For a contract update, use `go generate ./...` with Buf available, then `python3 scripts/generate-contracts.py --check` to prove the committed output matches. Keep Arc.Go out of the client graph. Record deliberate differences and gaps with executable parity evidence.
- **Arc.Go** owns its HTTP behavior and integration modules. Keep Chronicle dependencies in its Chronicle integration and database drivers in their own modules, off the root graph. Prove a changed wire result through HTTP and record only the behavior the check exercised.

For example, if an Arc HTTP result changed in the Chronicle integration, run its own module checks and verify the result from a consumer. Passing only the root tests does not cover that integration.

## Documentation gates

Use the repository's documentation publication checks for changed pages. For a capability claim, also run the owning module's executable parity check; publication does not verify runtime behavior.

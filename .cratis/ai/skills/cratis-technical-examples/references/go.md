# Go technical examples

## Contents

- Default path
- Excerpt checks
- Gates
- Package checks
- Not supported in this SDK

Go is not a variant of the shared-page tabs: no shared Chronicle or Arc page
shows a Go tab, and a Go file in the `client-snippets` folder of a
repository's `Documentation` folder never appears in one. Go example code
lives on the Chronicle Go client's and Arc for Go's own pages. Names such as
`ParcelDispatched` are illustrative.

## Default path

1. Write the example as compiled Go in the repository: a runnable `Example...`
   function in a `_test.go` file, or a program in the repository's examples.
   Done when `go test ./...` compiles it. An `Example` function runs only
   when it ends with an `// Output:` comment.
2. Show it, or an excerpt of it, in a `go` fence on the page.
3. Add an excerpt check that fails when the fence and the compiled code drift
   (see Excerpt checks). Done when changing either side makes the check fail.

Never publish a Go fence that no compiled file backs. A fence with no excerpt
check is a one-time review; report it that way.

## Excerpt checks

Each check is bespoke to its page. Extend the nearest existing one rather than
inventing a new mechanism.

- **Chronicle Go client:** a Go test reads the page and compares its `go`
  fences, in order, with compiled code. Whole-file examples are compared token
  by token, so formatting differences do not matter. For excerpts, the
  compiled source marks each region with `// <name>:start` and
  `// <name>:end` comments, and the test compares the page's fences with those
  regions in order.
- **Arc for Go:** a Python check script beside the code compares a compiled
  declaration or function with its fence, either after `gofmt` or exactly with
  tabs expanded. Some pages mark the fence with an HTML comment just above it,
  such as `<!-- <topic>-snippet: <Name> -->`, so the script can find it.

## Gates

- `go vet ./...` and `go test -count=1 ./...` from the module root. CI also
  runs the tests with `-race`. Keep the code `gofmt`-formatted.
- For Arc for Go, also run the excerpt check script for the code you changed
  with `python3`, from the folder its CI step uses. Pass: exit 0.

## Package checks

1. Create a scratch module outside the repository
   (`go mod init example.com/scratch`).
2. Add the latest release: `go get github.com/cratis/chronicle.go@latest` or
   `go get github.com/cratis/arc.go@latest`. Arc.Go's nested modules
   (`integrations/chronicle`, `integrations/mongodb`, `recipes`, `tools`) have no
   release tags, so a root release does not provide them; report an example that
   imports one as not verifiable against a release.
3. Paste the example unchanged and run `go build ./...` and `go vet ./...`.
   A package under `internal/` does not resolve outside its module, so an
   example that needs one is not usable by readers.

Done when it builds against the published module. Delete the scratch module
afterwards.

## Not supported in this SDK

- **Client snippets and tabs on shared pages:** not supported. Describe the
  Go shape on the Go SDK's own pages instead.
- **Generic page-example check:** not supported. Back every fence with
  compiled code and an excerpt check as in Default path.
- **Tutorial check:** not supported. Base a multi-step walkthrough on a
  maintained example the repository builds, run it yourself and report the
  run as manual.

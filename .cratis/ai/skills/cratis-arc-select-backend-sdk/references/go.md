# Go: prove a command on the owning host

Use the root `github.com/cratis/arc.go` module in the Go service that owns the command. For a clean probe, use Go 1.26 or later, run `go mod init example.org/dispatch` and `go get github.com/cratis/arc.go`, and save this as `dispatch_test.go`. No database, generator or listener is needed.

```go
package dispatch_test

import (
    "context"
    "encoding/json"
    "net/http/httptest"
    "strings"
    "testing"

    arc "github.com/cratis/arc.go"
    "github.com/cratis/arc.go/commands"
)

type Dispatch struct {
    Depot string `json:"depot" validate:"required"`
}

func TestDispatch(t *testing.T) {
    b, err := arc.NewBuilder(arc.Options{})
    if err != nil { t.Fatal(err) }
    // A test-local dispatch count makes unintended execution observable.
    calls := 0
    handler := commands.Invoke(func(_ context.Context, _ *commands.Invocation, c Dispatch) (string, error) {
        calls++
        return c.Depot, nil
    })
    if err := commands.Register[Dispatch](b, handler); err != nil { t.Fatal(err) }
    app, err := b.Build()
    if err != nil { t.Fatal(err) }
    if err := app.Start(t.Context()); err != nil { t.Fatal(err) }
    t.Cleanup(func() {
        if err := app.Shutdown(context.Background()); err != nil { t.Error(err) }
    })

    result, err := commands.Execute[string](t.Context(), app.Commands(), Dispatch{Depot: "West"})
    if err != nil { t.Fatal(err) }
    value, present := result.Response()
    if !result.IsSuccess() || !present || value != "West" || calls != 1 { t.Fatal(result) }

    for _, probe := range []struct {
        path, body string
        status, delta int
    }{
        {"/api/dispatch", `{"depot":"East"}`, 200, 1},
        {"/api/dispatch/validate", `{"depot":"East"}`, 200, 0},
        {"/api/dispatch", `{}`, 400, 0},
    } {
        before := calls
        r := httptest.NewRequest("POST", probe.path, strings.NewReader(probe.body))
        r.Header.Set("Content-Type", "application/json")
        w := httptest.NewRecorder()
        app.ServeHTTP(w, r)
        var wire struct {
            Success bool `json:"isSuccess"`
            Valid bool `json:"isValid"`
            Response string `json:"response"`
            Findings []json.RawMessage `json:"validationResults"`
        }
        if err := json.Unmarshal(w.Body.Bytes(), &wire); err != nil { t.Fatal(err) }
        ok := probe.status == 200
        if w.Code != probe.status || calls-before != probe.delta || wire.Success != ok || wire.Valid != ok ||
            (!ok && len(wire.Findings) == 0) || (probe.delta == 1 && wire.Response != "East") {
            t.Fatal(probe.path, w.Code, w.Body.String(), calls-before)
        }
    }
}
```

Run `go mod tidy` and `go test -run '^TestDispatch$' .`. A nil execution error alone is not success. Check the result and response presence; an absent response and a present zero value differ.

For a command with a method `Handle(context.Context) (string, error)` on a `Dispatch` value receiver, register `commands.Handle(Dispatch.Handle)` instead of the closure. For existing services, retain their registered path, identity setup and handler dependencies. Use `app.Run(ctx, addr)` instead of the test lifecycle when serving on a listener.

## Not supported in this SDK

- Inferring a durable append from a successful command or typed reply — this probe only changes test memory. When durability matters, wire the event-store integration and read the expected event back from the intended stream independently. Use `cratis-chronicle-select-client` to choose the store client.

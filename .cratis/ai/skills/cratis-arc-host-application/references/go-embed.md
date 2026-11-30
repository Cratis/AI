# Go: mount Arc in an existing HTTP host

## Contents

- Default: `net/http`
- Third-party routers
- Shut both down together
- A browser frontend on another origin
- Join a caller's trace

A built and started `*arc.Application` is a plain `http.Handler`. Use this when the service already has a router; otherwise let `app.Run` own the listener. The host must hand Arc the original URL and every method (including the custom `QUERY` method), must not add a body to Arc's empty 404/405 responses, and must keep flushing and connection hijacking available for SSE and WebSocket.

There is no importable adapter package for these hosts: put the few lines below in an application-owned package. Call `app.Start(ctx)` before serving.

## Default: `net/http`

```go
mux := http.NewServeMux()
mux.HandleFunc("GET /healthz", func(w http.ResponseWriter, _ *http.Request) { w.WriteHeader(http.StatusNoContent) })
mux.Handle("/", app)
server := &http.Server{Addr: "127.0.0.1:8080", Handler: mux, ReadHeaderTimeout: 5 * time.Second}
```

Host routes win for their exact method and path; everything else reaches Arc. The embedding host owns the listener and its timeouts.

## Third-party routers

| Router | Mount | Trap |
|---|---|---|
| Chi | `chi.RegisterMethod("QUERY")` before creating the router, then `router.Mount("/", app)` | A `NotFound`, `MethodNotAllowed` or another `/*` route takes requests before Arc. |
| Echo (current major) | `e.Any("/*", echo.WrapHandler(app))` | Older majors register a fixed method list in `Any`; add `QUERY` explicitly there. |
| Gin | `engine.NoRoute(...)` with the bridge below | `gin.WrapH(app)` alone appends Gin's own 404 body and leaves a WebSocket handshake buffered. |

```go
// Gin defers WriteHeader; commit it immediately so Arc's empty 404 stays empty
// and a 101 upgrade is sent before the connection is hijacked.
type immediateWriter struct{ gin.ResponseWriter }

func (w immediateWriter) WriteHeader(status int) {
    w.ResponseWriter.WriteHeader(status)
    w.WriteHeaderNow()
}
func (w immediateWriter) Unwrap() http.ResponseWriter { return w.ResponseWriter }

engine.NoRoute(func(c *gin.Context) {
    app.ServeHTTP(immediateWriter{c.Writer}, c.Request)
    c.Writer.WriteHeaderNow()
})
```

A user authenticated by router middleware is not an Arc principal. Register an Arc authentication handler, or have verified middleware install the principal and register `authentication.HostPrincipal()`; see `cratis-arc-authorize-request`.

## Shut both down together

HTTP shutdown waits for active SSE handlers, and only Arc shutdown cancels their sources. Start both, then join both, each with a fresh budget rather than the canceled signal context:

```go
func ShutdownHost(app *arc.Application, server *http.Server) error {
    httpCtx, cancelHTTP := context.WithTimeout(context.Background(), 5*time.Second)
    defer cancelHTTP()
    arcCtx, cancelArc := context.WithTimeout(context.Background(), 5*time.Second)
    defer cancelArc()
    httpStopped := make(chan error, 1)
    go func() { httpStopped <- server.Shutdown(httpCtx) }()
    return errors.Join(app.Shutdown(arcCtx), <-httpStopped)
}
```

Close host-owned resources such as a tracing provider only after both have joined.

## A browser frontend on another origin

Arc sets no CORS headers and answers `OPTIONS` with 405; the host supplies CORS and CSRF protection. Skip this when an ingress or gateway already applies that policy. Two settings must name the same exact `scheme://host[:port]` origins:

1. Before `arc.NewBuilder`: `Observable: arc.ObservableOptions{AllowedOrigins: []string{frontend}}`. Without it, cross-origin WebSockets and hub SSE get 403 from Arc even though CORS allows the frontend.
2. Around the started application: the standard library's cross-origin protection plus a CORS handler.

```go
func Protect(app http.Handler, trustedOrigins ...string) (http.Handler, error) {
    csrf := http.NewCrossOriginProtection()
    trusted := make(map[string]bool, len(trustedOrigins))
    for _, origin := range trustedOrigins {
        if err := csrf.AddTrustedOrigin(origin); err != nil { return nil, err }
        trusted[origin] = true
    }
    return cors(trusted, csrf.Handler(app)), nil
}

func cors(trusted map[string]bool, next http.Handler) http.Handler {
    return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
        header := w.Header()
        header.Add("Vary", "Origin")
        origin := r.Header.Get("Origin")
        if !trusted[origin] { next.ServeHTTP(w, r); return }
        header.Set("Access-Control-Allow-Origin", origin)
        header.Set("Access-Control-Allow-Credentials", "true")
        if r.Method != http.MethodOptions || r.Header.Get("Access-Control-Request-Method") == "" {
            header.Set("Access-Control-Expose-Headers", "X-Correlation-ID")
            next.ServeHTTP(w, r)
            return
        }
        header.Add("Vary", "Access-Control-Request-Method")
        header.Add("Vary", "Access-Control-Request-Headers")
        header.Set("Access-Control-Allow-Methods", "GET, HEAD, POST, QUERY")
        header.Set("Access-Control-Allow-Headers", "Authorization, Content-Type, X-Allowed-Severity, X-Ignore-Warnings, X-Correlation-ID, x-cratis-tenant-id")
        header.Set("Access-Control-Max-Age", "600")
        w.WriteHeader(http.StatusNoContent)
    })
}
```

Serve the returned handler instead of `app`. Behaviour to expect:

- The protection treats GET, HEAD and OPTIONS as safe and checks every other method, so a cross-site `QUERY` is rejected with 403 like a cross-site POST, before Arc runs. Browsers always preflight `QUERY`.
- A cross-site snapshot GET from an untrusted origin still runs; the browser hides the response because it carries no CORS grant. Do not make a GET query change state.
- Requests without `Origin` or `Sec-Fetch-Site` (server to server) and same-origin requests are unchanged.
- Never reflect an arbitrary `Origin` together with `Access-Control-Allow-Credentials: true`. Extend the allowed-headers list with any custom header the frontend sends, including a changed correlation or tenant header name.

## Join a caller's trace

Arc has no tracing dependency. Wrap the application with the OpenTelemetry HTTP server instrumentation and name spans from `app.Endpoints()` (each has `Method` and `Path`): Arc does its own routing, so the default span name would be the method alone, and `QUERY` would be named `HTTP`. Fall back to the bare method for unmapped paths so a caller cannot create unbounded span names. Pass the tracer provider and propagator explicitly rather than relying on globals; handlers then find the server span in their context. For metrics, logging and backend operation diagnostics use `cratis-observability`.

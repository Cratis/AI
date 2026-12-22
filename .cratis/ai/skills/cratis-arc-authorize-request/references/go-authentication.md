# Go: establish who is calling

Arc authorizes against an `identity.Principal`. It verifies no credentials itself: the host supplies an ordered chain of authentication handlers in `arc.Options.Authentication`, and with no handlers every caller is anonymous. Pick one source of identity.

| Source of identity | Register |
|---|---|
| Host middleware or an identity library already verifies the credential (default) | The middleware calls `identity.WithPrincipal(ctx, principal)` on the request context; register `authentication.HostPrincipal()`. |
| The application verifies bearer tokens itself | An application-owned handler, below. |
| An authenticating ingress forwards `x-ms-client-principal` headers | `authentication.MicrosoftIdentityPlatform(...)`; see `cratis-arc-host-application`. |

## The handler contract

A handler implements `Authenticate(context.Context, *http.Request) (authentication.Result, error)`; `authentication.HandlerFunc` adapts a function. Handlers run in order for every request, are shared across goroutines, and must not read the request body.

| Return | Effect |
|---|---|
| `authentication.Anonymous()` | No credential for this handler; the next handler runs. When all are exhausted the caller is anonymous and authorization decides: 403 on a protected operation, success on a public one. |
| `authentication.Authenticated(principal)` | Stops the chain; the principal reaches commands, queries and policies. Returns an error for a principal that is not authenticated. |
| `authentication.Failed(reason)` | A presented credential was rejected. Stops the chain with 401, even for a public operation. The reason stays in server diagnostics. |
| a non-nil `error` | Server fault (500), logged at Error. Never wrap token or header text in it. |

Build the principal with `identity.NewPrincipal(identity.PrincipalData{ID, Name, AuthenticationType, Roles, Claims})`. A nonempty `AuthenticationType` is what makes it authenticated; `NewPrincipal` checks nothing, so construct it only from a verified credential. Roles are the explicit `Roles` list, exact and case-sensitive, never inferred from claims.

## Verify a bearer token

There is no built-in JWT verifier. Write the handler around a JWT library; this one uses `github.com/golang-jwt/jwt/v5`:

```go
type Claims struct {
    jwt.RegisteredClaims
    Name  string   `json:"name,omitempty"`
    Roles []string `json:"roles,omitempty"`
}

func Bearer(key jwt.Keyfunc, options ...jwt.ParserOption) authentication.Handler {
    parser := jwt.NewParser(options...)
    return authentication.HandlerFunc(func(ctx context.Context, r *http.Request) (authentication.Result, error) {
        headers := r.Header.Values("Authorization")
        if len(headers) == 0 { return authentication.Anonymous(), nil }
        if len(headers) != 1 { return authentication.Failed("ambiguous authorization header"), nil }
        parts := strings.Fields(headers[0])
        if len(parts) == 0 || !strings.EqualFold(parts[0], "Bearer") { return authentication.Anonymous(), nil }
        if len(parts) != 2 { return authentication.Failed("invalid bearer token"), nil }
        claims := &Claims{}
        if _, err := parser.ParseWithClaims(parts[1], claims, key); err != nil {
            return authentication.Failed("invalid bearer token"), nil
        }
        if claims.Subject == "" { return authentication.Failed("bearer token has no subject"), nil }
        return authentication.Authenticated(identity.NewPrincipal(identity.PrincipalData{
            ID: claims.Subject, Name: claims.Name, AuthenticationType: "Bearer", Roles: claims.Roles,
            Claims: []identity.Claim{{Type: "sub", Value: claims.Subject}}, // read by callerIdentity=id, which never uses ID
        }))
    })
}

bearer := Bearer(
    func(*jwt.Token) (any, error) { return verificationKey, nil },
    jwt.WithValidMethods([]string{"RS256"}), // the issuer's exact algorithm
    jwt.WithIssuer(issuer), jwt.WithAudience(audience), jwt.WithExpirationRequired(),
)
builder, err := arc.NewBuilder(arc.Options{Authentication: []authentication.Handler{bearer}})
```

- Always pin the algorithm, issuer and audience and require expiry: the parser accepts whatever the options do not forbid.
- Reject tokens that are not access tokens according to the issuer's documented profile (for example in a `Validate() error` method on the claims type); an ID token is not an API credential.
- Supply verification keys the service already holds; never fetch a key from a URL named in an unverified token.
- A missing header or another scheme stays anonymous. A bearer token that fails verification is 401 and nothing runs.

## Read the caller

Inside handlers and policies: `identity.PrincipalFrom(ctx)` returns the principal and whether one was installed; a command or query context exposes the same snapshot as `Principal()`.

| `identity.Principal` | Meaning |
|---|---|
| `ID()`, `Name()` | Verified subject and display name. |
| `IsAuthenticated()`, `AuthenticationType()` | Authenticated when the type is nonempty. |
| `Roles()`, `HasRole(role)` | Exact role match. |
| `Claims()`, `Claim(type)` | Ordered claims; first value of a type with presence. |

## The signed-in user for a frontend

The host answers `GET /.cratis/me` with `id`, `name`, `isAuthenticated`, `isAuthorized`, `roles` and application `details`: 401 with an empty body for an anonymous caller, 403 when the details provider denies. Register the provider with `arc.RegisterIdentityDetails` (see `cratis-arc-host-application`); its `IsUserAuthorized` decides entry to the application, never permission for an operation.

## Errors to react to

| `errors.Is` target | Meaning |
|---|---|
| `authentication.ErrFailed` | A credential was rejected (the `*authentication.Failure` carries `Reason()`). |
| `authentication.ErrInvalidPrincipal` | `Authenticated` was given an unauthenticated principal. |
| `authentication.ErrInvalidHandler` | A nil handler was configured; the builder fails. |
| `authorization.ErrDenied` | A decision denied; the reason is not in the error text. |
| `authorization.ErrUnknownPolicy`, `ErrDuplicate`, `ErrUnsupportedScheme`, `ErrInvalidConfiguration` | A declaration or policy registration is wrong; `Build` fails. `*authorization.ConfigurationError` names the target and policy. |
| `authorization.ErrIdentityChanged` | The principal or tenant changed during an operation; the operation is refused. |
| `authorization.ErrFrozen` | A policy was registered after `Build`. |

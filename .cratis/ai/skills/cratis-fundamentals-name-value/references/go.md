# Generating values in Go

## Contents

- Prerequisites
- Default: a self-generating identity
- Generate in the command handler
- Append to a generated identity
- Specs
- Other strategies
- Keep secrets off the causation chain
- Shared concepts
- Not supported in this SDK

Go's only Cratis generator is a random UUID, also offered as a Chronicle event source id. Everything else comes from the standard library, called inside the concept's own constructor. `OrderID`, `PlaceOrder`, `InviteCode`, `APIKey` and `InvoiceReference` are illustrative names.

## Prerequisites

- In an Arc.Go application import `github.com/cratis/arc.go/concepts`; its `UUID` and `NewUUID` are the Fundamentals ones. Without Arc.Go import `github.com/cratis/fundamentals.go/concepts`.
- For Chronicle append targets, the Arc.Go Chronicle integration `github.com/cratis/arc.go/integrations/chronicle`, imported as `integration`.
- Declaring the concept and its forwarding codecs belongs to `cratis-fundamentals-concept`; the examples show only the generation code.
- Take randomness only from `crypto/rand`. `math/rand` and `math/rand/v2` are predictable and never produce an identity, code or secret.

## Default: a self-generating identity

Go has no generator contract. The convention is a constructor in the concept's package, so every call site gets the same strategy:

```go
package orders

import "github.com/cratis/arc.go/concepts"

type OrderID concepts.UUID // plus the forwarding codecs from cratis-fundamentals-concept

func NewOrderID() (OrderID, error) {
	id, err := concepts.NewUUID()
	return OrderID(id), err
}
```

- `concepts.NewUUID() (UUID, error)` returns an RFC 9562 version 4 UUID filled from `crypto/rand`; its text is lowercase and dashed. Return the error to the caller: on failure the value is the zero UUID, which means "not set" (`IsZero()`).
- When a value depends on the operation's time, take a `time.Time` parameter (`NewInvoiceReference(at time.Time)`) and pass the command's received time. A constructor must not read the clock itself, because then a spec cannot fix the value.
- Add a constructor only to concepts the application creates. A concept that is always supplied by the caller gets none.

## Generate in the command handler

There are no generated handler parameters. Call the constructor inside `Handle`, return the value as the response, and keep it out of the command's fields:

```go
type PlaceOrder struct {
	Customer string `json:"customer" validate:"required"`
}

func (c PlaceOrder) Handle(context.Context) (OrderID, error) {
	return NewOrderID()
}

// composition
err := commands.Register(builder, commands.Handle(PlaceOrder.Handle))
```

The response JSON carries the id as a UUID string. For a value derived from the operation, read the operation's instant and tenant from the command context. That way every value made in one command shares one instant:

```go
cc, _ := commands.ContextFrom(ctx)
ref, err := NewInvoiceReference(cc.ReceivedAt()) // cc.Tenant() is the tenancy.ID
```

`ReceivedAt()` comes from `arc.Options.Clock` (default `time.Now`).

## Append to a generated identity

With the Arc.Go Chronicle integration, return the new identity together with the events. A response that is an `integration.EventSourceID`, or a concept with an `AsEventSourceID()` method, becomes the event source of every bare returned event and is still the client's response:

```go
func (id OrderID) AsEventSourceID() integration.EventSourceID {
	return integration.EventSourceID(concepts.UUID(id).String())
}

type OrderPlaced struct {
	Customer string `json:"customer"`
}

func (c PlaceOrder) Handle(context.Context) (commands.Outcome[OrderID], error) {
	id, err := NewOrderID()
	if err != nil {
		return commands.Outcome[OrderID]{}, err
	}
	return commands.Respond(id, OrderPlaced{Customer: c.Customer}), nil
}
```

- Without a concept, `integration.NewEventSourceID() (EventSourceID, error)` makes a UUID-form source id; respond with it the same way.
- A raw `concepts.UUID` response does **not** retarget events. An event wrapped in `integration.EventForSource(id, event)` keeps its own target.
- A command that declares no event source already appends to a fresh random source id. Declaring one means a `GetEventSourceID()` method, a configured source selector, an `arc:"key"` field, or a field whose type is `EventSourceID` or has `AsEventSourceID()`. That id is not in the response, so generate explicitly and respond whenever the caller needs it.
- Nothing checks automatically that the generated source has no events yet. A random UUID makes a collision negligible, so never derive a new target's identity from the input.
- To require an empty source explicitly (a short or patterned identity, or a create that must never extend existing history), return the events with a no-matching-event scope. If the source has history in any stream, the command fails with a `concurrencyViolation` validation result and nothing is appended:

```go
source := id.AsEventSourceID()
batch := integration.EventsWithScopes(
	[]integration.EventValue{integration.EventForSource(source, OrderPlaced{Customer: c.Customer})},
	integration.LabeledScope{Label: string(source), Filter: integration.Filter{Source: source},
		Expectation: integration.Expectation{Kind: integration.NoMatchingEvent}})
return commands.Respond(id, batch), nil
```

  The label must equal the source. Leave the route and event types out of the filter so history in any stream counts.
- With the Chronicle.Go client and no Arc, convert the text yourself: `events.SourceID(concepts.UUID(id).String())`.

## Specs

By default, read the value from the response and assert its format:

```go
result, err := arctest.NewCommand[PlaceOrder, OrderID](fixture).
	Execute(t.Context(), PlaceOrder{Customer: "Contoso"})
id := arctest.RequireResponse(t, result, err)
if concepts.UUID(id).IsZero() {
	t.Fatal("expected a generated order id")
}
```

To pin the exact value, pass the constructor into the handler and register it through a closure. A spec then registers a fixed one:

```go
func (c PlaceOrder) Handle(_ context.Context, newID func() (OrderID, error)) (OrderID, error) {
	return newID()
}

func RegisterPlaceOrder(builder *arc.Builder, newID func() (OrderID, error)) error {
	return commands.Register(builder, commands.Handle(func(c PlaceOrder, ctx context.Context) (OrderID, error) {
		return c.Handle(ctx, newID)
	}))
}

// production: RegisterPlaceOrder(builder, NewOrderID)
// spec:       RegisterPlaceOrder(builder, func() (OrderID, error) { return pinned, nil })
```

- Fix the received time with `arc.NewBuilder(arc.Options{Clock: func() time.Time { return fixed }})`.
- Fix the tenant by executing with `tenancy.WithTenant(t.Context(), tenant)`, where `tenant` comes from `tenancy.ParseID`. Without it, `Tenant()` is unset.

## Other strategies

Each strategy goes inside the concept's constructor:

```go
// Token, API key, reset link: 32 random bytes, URL-safe base64 without padding.
func NewAPIKey() APIKey {
	key := make([]byte, 32)
	rand.Read(key) // crypto/rand; never returns an error, stops the program if the OS source fails
	return APIKey(base64.RawURLEncoding.EncodeToString(key))
}

// Readable code over a look-alike-free alphabet; uniform per character.
const readable = "23456789ABCDEFGHJKMNPQRSTUVWXYZ"

func randomText(alphabet string, length int) (string, error) {
	out := make([]byte, length)
	size := big.NewInt(int64(len(alphabet)))
	for i := range out {
		n, err := rand.Int(rand.Reader, size)
		if err != nil {
			return "", err
		}
		out[i] = alphabet[n.Int64()]
	}
	return string(out), nil
}
```

| Need | Go |
| --- | --- |
| Random bytes as hex / typeable base32 | `hex.EncodeToString(b)` (lowercase) / `base32.StdEncoding.WithPadding(base32.NoPadding).EncodeToString(b)` (uppercase) |
| Compact random string | `rand.Text()`: an uppercase base32 string with at least 128 random bits |
| Short code people type | `randomText(readable, 8)` (about 40 bits); back it with a uniqueness check and an expiry |
| Integer in an inclusive range | `n, err := rand.Int(rand.Reader, big.NewInt(max-min+1))`, then `min + n.Int64()` |
| Time-ordered UUID (v7) | `u, err := uuid.NewV7()` from `github.com/google/uuid`, then `OrderID(u)`; both are 16 bytes in the same order |
| Name-based UUID (v5) | `uuid.NewSHA1(namespace, []byte(name))` from `github.com/google/uuid`, with the application's own namespace UUID; canonicalize the name first |
| SHA-256 digest of a token | `sum := sha256.Sum256([]byte(token))`, then `hex.EncodeToString(sum[:])` (64 lowercase hex characters) |

A pattern with a date and a check digit is composed by hand. This Luhn helper counts every ASCII digit in the payload, including digits in literals and dates:

```go
func luhn(payload string) string {
	sum, double := 0, true
	for i := len(payload) - 1; i >= 0; i-- {
		c := payload[i]
		if c < '0' || c > '9' {
			continue
		}
		d := int(c - '0')
		if double {
			if d *= 2; d > 9 {
				d -= 9
			}
		}
		sum += d
		double = !double
	}
	return string(rune('0' + (10-sum%10)%10))
}

func NewInvoiceReference(at time.Time) (InvoiceReference, error) {
	digits, err := randomText("0123456789", 6)
	if err != nil {
		return "", err
	}
	payload := "INV-" + at.UTC().Format("2006") + "-" + digits
	return InvoiceReference(payload + luhn(payload)), nil
}
```

To validate a received value, recompute: `n := len(v); n > 1 && luhn(v[:n-1]) == v[n-1:]`. Check the helper in a spec against a published vector: `luhn("7992739871")` is `"3"`.

## Keep secrets off the causation chain

Arc.Go does not record command input values in the causation it attaches to appended events. They are recorded only through the integration's `Audit` callback (`func(commands.CommandContext) map[string]string`, on `integration.Options` or `sdk.Config`). Return only approved scalars from it, never a token, key, code or personal data. A secret still belongs outside event payloads and logs. Encryption belongs to `cratis-chronicle-protect-personal-data`.

## Shared concepts

A slice is a Go package. When slices of one feature share a meaning, move the concept and its constructor to the feature's package. Go rejects import cycles, so that package must not import its slices.

## Not supported in this SDK

- Time-ordered (v7) and name-based (v5) UUIDs: use `github.com/google/uuid` as shown in Other strategies.
- ULID and TypeID: use a v7 UUID concept for a sortable identity. Do not hand-roll either encoding.
- NanoID, the random-bytes generator and its encodings, integer range, the pattern language, check algorithms and check validation, and the SHA-256 helper: use the `crypto/rand`, `encoding/*` and `crypto/sha256` forms in Other strategies. Only Luhn is shown; test any other check algorithm against published vectors.
- A generation context and the generator contracts: use a `NewX` constructor, with a `time.Time` parameter fed from `ReceivedAt()` when time matters.
- Generated handler parameters, the automatic freshness guard, generated-value captures and their failure results: generate in `Handle` and return the value as the response; require an empty source with an explicit `NoMatchingEvent` scope (Append to a generated identity).
- Pinning by name, allowing generation and the scenario clock and tenant controls: inject the constructor, set `arc.Options.Clock` and use `tenancy.WithTenant`, as in Specs.
- A not-audited marker is not needed: values reach causation only through `Audit`.

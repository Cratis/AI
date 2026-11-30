# Receive Studio webhooks

## Contents

- When to use it
- Set up
- The delivery
- Verify the signature
- Respond, retries and duplicates
- Rotate or remove

## When to use it

Use a webhook when another system must react to a board change: start a pipeline when a slice becomes ready, post to a chat, or keep another tool in step. Use the MCP tools instead to read or change a board.

## Set up

Only a maintainer of the organization can add a webhook, in Studio under Settings > Webhooks; no MCP tool manages webhooks. Ask the maintainer for:

- the address: `https` on a public host (private-network, loopback and plain `http` addresses are refused);
- optional filters: one board, kinds of board, kinds of item and kinds of change;
- the signing secret, which Studio shows once. Store it as a secret.

A webhook receives only changes made after it was added.

## The delivery

A `POST` with a JSON body (`Content-Type: application/json; charset=utf-8`) and these headers:

| Header | Meaning |
| --- | --- |
| `X-Studio-Signature` | `t=<unix seconds>,v1=<hex HMAC-SHA256>` |
| `X-Studio-Delivery` | The delivery id; the same on every retry |
| `X-Studio-Event` | The kind of change, such as `slice.statusChanged` |
| `X-Studio-Delivery-Attempt` | `1` for the first try, `2` for the first retry, and so on |

| Body member | Meaning |
| --- | --- |
| `id` | The delivery id, equal to `X-Studio-Delivery` |
| `kind` | The item, then what happened, in camel case: `slice.statusChanged`, `feature.added`, `comment.commented` |
| `organization` | The organization |
| `occurred` | When the change happened |
| `sequenceNumber` | The change's position in the organization's log of changes; it only grows |
| `board` | `kind` (`EventModel`, `Brainstorming`, `Concepts` or `Design`) and `id` |
| `item` | `kind`, `id` and `name` of what changed |
| `action` | `Added`, `Renamed`, `Removed`, `Moved`, `Updated`, `StatusChanged`, `Commented` or `Restored` |
| `event` | The underlying change, with `type` and `content` |

Item kinds: `Board`, `ModuleCollection`, `Module`, `Feature`, `Slice`, `Command`, `Event`, `ReadModel`, `Actor`, `Specification`, `StickyNote`, `Comment`, `Chat` and `Region`.

Treat `event.content` as informational and tolerate unknown members. A retry sends exactly the same body.

## Verify the signature

The signature is the lowercase hex HMAC-SHA256 of the text `<t>.<body>`, keyed with the signing secret. `<t>` is the number in the header; `<body>` is the raw request body exactly as received.

1. Read the raw body before parsing it. Re-serialized JSON has different bytes and fails the check.
2. Split the header on commas; read `t` and every `v1`.
3. Refuse the delivery when `t` is more than five minutes from the current time.
4. Compute the HMAC and compare it with each `v1` in constant time. Accept when one matches.

Refuse a delivery that fails any step before acting on it.

## Respond, retries and duplicates

- Answer with any `2xx` status within 10 seconds. Do slow work after answering.
- Anything else is a failed attempt. Studio retries after 1 minute, 5 minutes, 30 minutes, 2 hours and 6 hours, and gives up after the sixth attempt.
- Delivery is at least once. Deduplicate on `X-Studio-Delivery` and make the handler safe to run twice.
- Order is not guaranteed. Use `sequenceNumber` and `occurred` when order matters.
- The webhook's Deliveries list in Studio shows each delivery as Delivered, Retrying or Given up, with the start of the receiver's response.

## Rotate or remove

A maintainer rotates the secret in Studio; the new secret is shown once and signs every later delivery. Update the receiver at the same time: deliveries that fail the check are retried. Removing a webhook stops deliveries to it.

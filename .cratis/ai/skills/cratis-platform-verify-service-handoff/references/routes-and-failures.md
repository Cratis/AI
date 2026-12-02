# Handoff routes and failures

## Choose the route for each direction

Find the receiver's actual sequence, then use the same proof steps for either direction:

| Route | Where to verify the source and destination |
| --- | --- |
| Same kernel | Source `outbox` in the matching source namespace → target `inbox-<source store>` in the mapped receiver namespace. Verify the target store's subscription selects the source, type and any tag or generation constraints. |
| Pinned federation | Receiver's binding names the peer address, remote outbox store/namespace, local target store/namespace and logical source. Verify the producer's grant for the receiver's certificate permits that remote scope and type, and the target store has a matching subscription for the binding's logical source. Read `inbox-<logical source>` on the receiver. A reply needs its own reverse binding, grant and matching subscription. |
| Hosted `Pull` (acceptor → enrolled dialer) | The subject's `AcceptorOutbound` policy identifies the acceptor's **source** outbox store/namespace and allowed types. Check that dialing is enabled. The dialer's `EventStore` and `Namespace` identify the destination; its subscription must match the dialer's `LogicalSource`. Read `inbox-<LogicalSource>` there. |
| Hosted `Serve` (enrolled dialer → acceptor) | The dialer's `Serve` must be enabled; its `EventStore` and `Namespace` identify the source outbox and `ServeEventTypes` can narrow it. The subject's `AcceptorInbound` entry identifies the acceptor's **target** store/namespace and allowed types. Read `inbox-hosted-<subject>` on the acceptor; route the consuming observer to that inbox. The inbound policy selects the types here, not the dialer's `Pull` subscription. |

A hosted connection can carry both directions; check both policies separately when a reply is required.
For a pinned link or hosted `Pull`, an event type needs a match from a subscription **without** a named-tag
filter; federation's selector does not match subscriptions with named-tag filters. `Idle` can mean no
subscription matched. Neither `Idle`, `Connecting`, a connected session, nor a clear last error proves any
particular event was delivered. A denied pinned pull waits 90 seconds before retrying, so fixing a grant
need not lead to immediate progress.

Federation carries the published generation, source identity, plain tags, stream route, subject, occurrence time
and correlation ID into a new local position. It replaces causation with a `Federation` entry and uses the
system identity as caused-by. Delivery is at least once with deduplication by origin and source position;
rows with the target store as their origin are rejected. In hosted `Serve` the authenticated origin is
`hosted-<subject>`, not the dialer's store name. Protected event types do not cross federation. Do not use
same-kernel generation conversion or named-tag filtering as evidence of a federation route.

## Where to look when an observation is missing

| Missing | Check | Investigate |
| --- | --- | --- |
| 2: fact stored, no outbox event | Publishing observer in the producer scope, its failures, and any append errors | No output change; translation or evolution decision; a private type refused by the outbox (`PrivateEventTypeCannotBeAppendedToOutbox`) |
| 3 on one kernel | Receiver's subscription; forwarding observer in the producer scope on `outbox` | Subscription type/tag/generation, missing or malformed source namespace, failed inbox append, incompatible target generation, or catch-up |
| 3 over pinned federation | Receiver binding state, last consumed source position, remote tail, lag and last error; producer grant; receiver subscription | Denied/revoked grant, wrong source or target scope, no eligible subscription, protected type, or lag; only a causation-matched inbox row proves transfer |
| 3 over hosted federation | Subject, policy entry for this direction, dial scope, and `Serve` settings or `Pull` subscription as applicable | A healthy opposite direction, missing or inactive policy, wrong policy namespace, type excluded, named-tagged `Pull` subscription, protected type, or reading the wrong inbox |
| 4: arrived, not in the ready query | Consumer observer on the actual inbox: last handled position and failures for this key; then the read model | Wrong input sequence, consumer mapping or sink, or query authorization/filtering; use `cratis-platform-diagnose-slice` inside the receiver |

Stop at the first missing observation. Do not replay shared streams or resend the command to manufacture a
pass: replaying the forwarding observer appends new inbox rows for events already delivered, and replaying
a consumer repeats its side effects. When recovery is needed, use `cratis-chronicle-cli-operations`.

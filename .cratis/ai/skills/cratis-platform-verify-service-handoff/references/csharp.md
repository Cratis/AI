# C# handoff verification

Call each owning service with the intended identity and tenant. Use `cratis-arc-invoke-command` for command results and `cratis-arc-expose-query` for the ready query result. An in-process handler or seeded state cannot substitute for the deployed boundary. When Arc MCP is enabled, discover and invoke its authorized tools as described in the capability catalog; Chronicle MCP is a separate server for kernel reads.

## Hosted federation

If the acceptor's operator has granted `chronicle.federation.manage`, use `IChronicleClient.FederationPolicies` on the **acceptor's** kernel. `GetPolicies()` returns subject status and directional entries; verify the matching subject, store, namespace and allowed event types for each direction. `GetLink(subject)` inspects one subject and `GetLinks()` lists them. A missing policy gives a null `GetLink` result.

`Connected` says a session is open. Check `Outbound` for what the dialer pulled and `Inbound` for what it served to this kernel. Lag is known only on `Inbound`; `InboundState` and `LastError` describe that direction. The counters are node-local and reset on restart. If reported state is missing or unclear, require the same scoped outbox and causation-matched inbox evidence rather than inferring what moved from aggregate traffic.

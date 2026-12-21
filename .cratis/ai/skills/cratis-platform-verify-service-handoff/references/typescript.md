# TypeScript handoff verification

Call the owning services through their deployed routes as the intended caller and tenant. See `cratis-arc-invoke-command` and `cratis-arc-expose-query` for request and result handling. Then follow the scoped Chronicle reads in the default path.

Not supported in this SDK: the Arc command/query MCP server — use the application HTTP routes. With `chronicle.federation.manage` on the acceptor kernel, verify the hosted policy and link with `client.federationPolicies.getPolicies()`, `getLinks()` or `getLink(subject)` (undefined when missing); on the enrolling kernel, `chronicle.federation.enroll` lets you read `client.federation.getStatus()`. Use Chronicle MCP or browser Workbench for inbox causation.

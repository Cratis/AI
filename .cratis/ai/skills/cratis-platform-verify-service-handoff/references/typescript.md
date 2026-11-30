# TypeScript handoff verification

Call the owning services through their deployed routes as the intended caller and tenant. See `cratis-arc-invoke-command` and `cratis-arc-expose-query` for request and result handling. Then follow the scoped Chronicle reads in the default path.

Not supported in this SDK: the Arc command/query MCP server and hosted federation policy/status client — use the application HTTP routes and ask the authorized Chronicle operator to verify the hosted policy and link. Use Chronicle MCP or browser Workbench for inbox causation.

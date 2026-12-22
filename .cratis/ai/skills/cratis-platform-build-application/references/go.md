# Build a Cratis application in Go

- **Start:** there is no application template. Create the Go module in its own stack and host Arc in it
  with `cratis-arc-host-application`, after `cratis-arc-select-backend-sdk`.
- **Code from the model:** not supported in this SDK. Implement every slice by hand from the accepted model
  with `cratis-platform-deliver-slice`.
- **From code back to a model:** partial. `arc-gen -screenplay-out <file>.play` exports command inputs,
  read models and queries, but no events, projections, reactors or slices. Trace those with
  `cratis-modeling-trace-existing-behavior`. `cratis screenplay generate`, `conform` and `cratis view`
  read .NET projects only.
- **The application's own MCP tools:** not supported in this SDK; keep operations on their Arc transport
  (`cratis-arc-expose-mcp-operation` gives the alternative).
- `cratis arc commands list --url <url>` and `cratis arc queries list --url <url>` list what a running
  application exposes.

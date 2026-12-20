# Build a Cratis application in TypeScript

- **Start:** scaffold a full-stack Node application with `cratis new --language typescript`
  (`cratis-platform-start-application`; run `cratis update` first for a current template set), or create the
  Node service in its own stack and host Arc in it with `cratis-arc-host-application`, after
  `cratis-arc-select-backend-sdk`.
- **Code from the model:** not supported in this SDK. Implement every slice by hand from the accepted model
  with `cratis-platform-deliver-slice`.
- **From code back to a model:** not supported in this SDK; `cratis screenplay generate`, `conform` and
  `cratis view` read .NET projects only. Trace the running behaviour with
  `cratis-modeling-trace-existing-behavior` and model it instead.
- **The application's own MCP tools:** not supported in this SDK; keep operations on their Arc transport
  (`cratis-arc-expose-mcp-operation` gives the alternative).
- `cratis arc commands list --url <url>` and `cratis arc queries list --url <url>` list what a running
  application exposes.

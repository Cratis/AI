# Build a Cratis application in Java

- **Start:** `cratis new --language java` creates the application (`cratis-platform-start-application`).
- **Code from the model:** not supported in this SDK. Implement every slice by hand from the accepted model
  with `cratis-platform-deliver-slice`. `cratis render --target axon` produces a Java application on Axon
  Framework, which is not a Cratis SDK application; choose it only when that is what the person wants.
- **From code back to a model:** not supported in this SDK; `cratis screenplay generate`, `conform` and
  `cratis view` read .NET projects only. Trace the running behaviour with
  `cratis-modeling-trace-existing-behavior` and model it instead.
- **The application's own MCP tools:** not supported in this SDK; keep operations on their Arc transport
  (`cratis-arc-expose-mcp-operation` gives the alternative).
- `cratis arc commands list --url <url>` and `cratis arc queries list --url <url>` list what a running
  application exposes.

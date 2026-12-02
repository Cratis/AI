# Build a Cratis application in C#

Every part of the route is available in this SDK.

- **Start:** `cratis new --language csharp` creates the application (`cratis-platform-start-application`).
- **Code from the model:** `cratis render` with the default `cratis` target renders accepted slices into a
  .NET application on Arc and Chronicle with a React frontend (`cratis-stage-render-slice`). Slices you
  write by hand follow `cratis-platform-deliver-slice`; both can live in one application.
- **From code back to a model:** `cratis screenplay generate` recovers a Screenplay from Arc, Marten or
  Critter Stack source; `cratis screenplay conform` compares the code's structure with an authored model;
  `cratis view` opens the project's event model in the browser without running it.
- **Event model in the running application:** with the `Cratis` metapackage and `AddCratis`/`UseCratis`,
  a Debug build running in the Development environment serves a read-only explorer at
  `/.cratis/event-model/`. A Release build, or any other environment, does not expose it automatically;
  never open it beyond the local machine without the owner's decision.
- **The application's own MCP tools:** opting chosen commands and queries in as tools is supported
  (`cratis-arc-expose-mcp-operation`).

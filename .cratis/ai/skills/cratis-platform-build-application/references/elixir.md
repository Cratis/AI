# Build a Cratis application in Elixir

- **Start:** there is no application template. Create the Mix project in its own stack and host Arc in it
  with `cratis-arc-host-application`, after `cratis-arc-select-backend-sdk`.
- **Code from the model:** not supported in this SDK. Implement every slice by hand from the accepted model
  with `cratis-platform-deliver-slice`.
- **From code back to a model:** the Arc event-model compiler generates the application's event model while
  it compiles. Add it to the project (the application module name is illustrative):

  ```elixir
  def project do
    [
      compilers: Mix.compilers() ++ [:arc_event_model],
      arc: [application: MyApp.Arc]
    ]
  end
  ```

  It writes `priv/cratis/event_model/`: a catalog, one document for the application, each module and each
  feature, and each document's Screenplay source. That output is generated evidence of what the code does,
  not an authored model; `cratis screenplay generate`, `conform` and `cratis view` read .NET projects only.
- **Event model in the running application:** the explorer is served at `/.cratis/event-model` when
  the application opts in (`event_model: true` in `config/dev.exs`; default `false`, `:auto` is rejected).
- **The application's own MCP tools:** not supported in this SDK; keep operations on their Arc transport
  (`cratis-arc-expose-mcp-operation` gives the alternative).
- `cratis arc commands list --url <url>` and `cratis arc queries list --url <url>` list what a running
  application exposes.

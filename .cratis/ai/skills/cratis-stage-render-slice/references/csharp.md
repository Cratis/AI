# The rendered .NET application

## Contents

- Prerequisites
- Build and prove the target
- Host hooks
- Your own types
- Dependencies
- Styles
- Table rows and form fields
- Configuration, identity and tracing
- Programmatic planning
- Not supported in this SDK

`Shop`, `CourierClient`, `CourierOptions` and the `Couriers` settings section are illustrative.

## Prerequisites

- A .NET SDK for the target framework named in the rendered `Directory.Build.props`.
- Node.js with Yarn (`corepack enable`). A render with `--repository-root` uses npm instead; the
  generated README names the tool.
- Docker with Compose v2 (`--wait` support) for the development Chronicle and MongoDB.

The rendered build is strict: nullable reference types are on, warnings are errors and code style is
enforced from the application's own `.editorconfig`. Code you add must build warning-free.

## Build and prove the target

From the destination:

1. `docker compose up -d --wait` starts Chronicle's development image (Chronicle on `35000`, MongoDB
   on `27017`) and returns once it is healthy. Data lives in named volumes and survives restarts and
   re-renders; `docker compose down --volumes` resets it.
2. `dotnet build Shop.slnx -c Debug` builds the application and writes the TypeScript proxies beside
   the C# files they come from. The frontend imports them, so build the backend first.
3. `dotnet test Shop.csproj -c Debug --no-build` runs the specifications. They live beside their
   slices (`when_*.cs`, and `when_*/`, `for_*/` and `given/` folders), compile into the application
   in Debug only and need no running services. A Release build removes them and their packages.
4. `dotnet run --project Shop.csproj` serves the backend on `http://localhost:5000`. Wait until
   `GET /healthz` answers healthy before querying it.
5. `yarn install`, then `yarn dev` for the Vite dev server (port `9000`; it proxies `/.cratis`, `/api`
   and `/swagger` to `localhost:5000`), or `yarn build` to type-check and write `wwwroot` for the
   backend to serve.

The CI workflow rendered with `--repository-root` runs the same sequence: one job restores, builds
Debug, runs `dotnet test --no-build` and builds Release; another builds Debug for the proxies, then
runs `npm install` and `npm run build`.

## Host hooks

The rendered `Program.cs` declares two optional partial methods and calls them. Implement them in
`Customizations/Program.cs`:

```csharp
using Customizations;
using Microsoft.Extensions.Options;

public partial class Program
{
    static partial void ConfigureServices(WebApplicationBuilder builder)
    {
        builder.Services
            .AddOptions<CourierOptions>()
            .Bind(builder.Configuration.GetSection(CourierOptions.Section))
            .Validate(options => options.BaseAddress is not null, "Couriers:BaseAddress is required.")
            .ValidateOnStart();

        builder.Services.AddHttpClient<CourierClient>((services, client) =>
            client.BaseAddress = services.GetRequiredService<IOptions<CourierOptions>>().Value.BaseAddress);
    }

    static partial void ConfigureApplication(WebApplication app)
    {
        app.MapGet(
            "/api/customizations/couriers/{id}",
            async (string id, CourierClient couriers, CancellationToken cancellationToken) =>
                await couriers.Find(id, cancellationToken) is { } courier ? Results.Ok(courier) : Results.NotFound());
    }
}
```

- Keep this file in the global namespace, with no `namespace` declaration. Declare the class as
  `public partial class Program` or `partial class Program` and copy the signatures exactly. A
  namespace or a changed signature fails the build with `CS0759`.
- `ConfigureServices(WebApplicationBuilder)` runs after every generated registration (availability,
  `AddCratis` with MongoDB and Chronicle, the Choreography silo, state machines and workflows,
  generated policies, provided values and sign-in) and before the host is built. The last
  registration of a service wins.
- `ConfigureApplication(WebApplication)` runs after the sign-in perimeter (when configured), static
  files, `UseCratis`, the `/healthz` health check and the fallback to `/index.html`, and before the
  host runs. Middleware added here runs after all of them.
- An unimplemented hook compiles away. When a hook already exists, add to it; a second
  implementation does not compile.
- Put endpoints under `/api`, which the dev server proxies, on a path no generated route uses, such
  as `/api/customizations/...`. They are anonymous unless you call `RequireAuthorization()` or
  application-wide sign-in is on.

## Your own types

Put adapters, options and services in `Customizations/*.cs`, in your own namespace:

```csharp
using System.Net;

namespace Customizations;

public class CourierOptions
{
    public const string Section = "Couriers";

    public Uri? BaseAddress { get; set; }
}

public record Courier(string Id, string Name);

public class CourierClient(HttpClient client)
{
    public async Task<Courier?> Find(string id, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync($"couriers/{Uri.EscapeDataString(id)}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Courier>(cancellationToken);
    }
}
```

- Never use the global namespace (except the `Program` hooks), the root namespace,
  `<RootNamespace>.Common` or a slice namespace. Generated code uses short type names resolved
  without looking at `Customizations/`, so a type there can shadow the type a generated reference
  means.
- The generated `GlobalUsings.cs` imports `Cratis.Arc.MongoDB`, `Cratis.Chronicle.Keys`,
  `MongoDB.Driver` and `System.Reactive.Subjects` into every file, yours included. Global usings,
  aliases or extension methods you add can make generated references ambiguous or change overload
  resolution; fix that in your code, never in generated files.
- A Release build removes `**/when_*.cs`, `**/when_*/**`, `**/for_*/**` and `**/given/**`. Never name
  production code that way; do write specifications for your types that way, for example
  `Customizations/for_CourierClient/when_finding_an_unknown_courier.cs`, and `dotnet test` runs them.

## Dependencies

The rendered project imports `Customizations/Dependencies.props` when it exists:

```xml
<Project>
  <ItemGroup>
    <ProjectReference Include="$(MSBuildThisFileDirectory)../../Adapters/Adapters.csproj" />
    <PackageReference Include="Your.Package" VersionOverride="x.y.z" />
  </ItemGroup>
</Project>
```

- `$(MSBuildThisFileDirectory)` anchors paths to `Customizations/`.
- Packages are managed centrally with transitive pinning. Either reference a package without a version
  and add its `PackageVersion` to `Directory.Packages.props` (a scaffold edit), or keep the pin here
  with `VersionOverride`. `Version` fails restore.
- The import is the last element of the project, so a property set here replaces the generated value.
  Set only what you mean to change.
- Specifications compile into the same project in Debug and see these references too.
- When bumping central versions, keep the Chronicle client, testing and development image versions
  aligned; the image tag is in `docker-compose.yml`.
- The rendered frontend `package.json` pins `@cratis/stage.runtime` to the Stage release that rendered the
  application, and every `@cratis/scene.*` package to the one Scene version that runtime declares as exact
  peer dependencies. Keep them as one set and never bump a Scene package on its own. A Scene release is not
  a Stage release: a newer Scene reaches the application only through a Stage release built against it.

## Styles

`.frontend/index.css` imports the Components tokens and styles, then sets the default font.
`.frontend/main.tsx` then loads `Customizations/styles.css` when it exists and waits for it before
React renders, so your declarations win:

```css
:root {
    font-family: system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif;

    --cratis-primary-color: #0f766e;
    --cratis-primary-color-text: #ffffff;
    --cratis-action-background: #0f766e;
    --cratis-action-background-hover: #115e59;
    --cratis-action-background-active: #134e4a;
    --cratis-action-text: #ffffff;
    --cratis-focus-ring: 0 0 0 3px #0f766e;
    --cratis-border-radius: 4px;
}
```

- Plain CSS processed by Vite; `@import` files beside it with relative paths.
- A token name the pinned Components version does not define has no effect.
- CSS installs nothing: add npm packages to `package.json`, a scaffold edit.
- Restart the dev server after creating or deleting the file.
- Styling only: screens and their bindings come from the model.

## Table rows and form fields

`Customizations/index.tsx` (or `index.ts` without JSX, never both) exports `customize`. Stage waits for it
before React renders; if the module fails to load or the function throws, the application does not render.

```tsx
import type { StageCustomize, StageFieldWrapperProps } from '@cratis/stage.runtime';

const FieldFrame = ({ command, field, children }: StageFieldWrapperProps) =>
    <div className={`field-${command}-${field}`}>{children}</div>;

export const customize: StageCustomize = stage => {
    stage.rowClass(({ readModel, row }) => readModel === 'ParcelSummary' && row.late ? 'late' : undefined);
    stage.fieldWrapper(FieldFrame);
};
```

- `rowClass` applies to every row of Stage's own tables, not to boards. `readModel` is set only when the
  table declares one.
- `fieldWrapper` applies to each top-level field of Stage's command forms. It must render `children`, or
  the field disappears from the form.
- Each hook holds one registration and the last one wins. A provider or wrapper that throws is logged in
  the browser console and skipped.
- Put the CSS for the classes in `Customizations/styles.css`. Stage's own table, form and chrome components
  cannot be replaced.

## Configuration, identity and tracing

Read [csharp-configuration.md](csharp-configuration.md) when the application needs settings or
secrets, application-wide sign-in, identity from an authenticating proxy, values a model provides
`from host`, event source ids in traces, or diagnostics that point into `.play` bodies.

## Programmatic planning

Read [Programmatic Cratis planning](csharp-planning.md) only when integrating the Stage planner.

## Not supported in this SDK

- Middleware ahead of the generated pipeline: no hook places it before static files, `UseCratis` or
  the sign-in perimeter. The only route is editing the scaffold `Program.cs`, which an
  application-scope render refuses unless it runs with `--keep-scaffold-edits`, which keeps the edit; `--force` overwrites it.
- Replacing a generated handler, a throwing stub or a refused construct through registrations or a
  second route: attach the implementation in the model, or agree a separately owned implementation.
- Frontend packages, extra dev-server proxy paths or new screens from `Customizations/`: edit the
  scaffold `package.json` or `.frontend/vite.config.ts` and protect the edit; screens change only in
  the model.
- Opting in to event source ids in traces from `Customizations/`: no seam is documented; change the
  scaffold telemetry callback (see the configuration reference).
- Signed forwarded identity through `cratis render`: there is no option; configure Arc's forwarded
  identity verification yourself (see the configuration reference).

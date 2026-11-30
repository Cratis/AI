# C# scaffolds

## Contents

- Prerequisites
- What the cratis template generates
- Run
- Smoke check
- Databases
- Aspire
- Chronicle only
- Gotchas
- Not supported in this SDK

C# offers all four templates. `MyApp`, `MyAppDbContext` and `OpenTicket` below are illustrative names;
`SomeModule`, `SomeFeature`, `Register` and `Listing` are the names the template itself generates.

## Prerequisites

- **.NET SDK** whose major version matches the generated `<TargetFramework>`. Before scaffolding,
  `cratis new <template> --language csharp --parameters` shows it as the only `Framework` choice; check
  `dotnet --list-sdks`.
- **Docker with the Compose plugin** for `cratis`, `cratis-chronicle-console` and `cratis-chronicle-web`.
  `cratis-aspire` needs Docker only; its app host starts the containers.
- **Node.js and Yarn** for `cratis` and `cratis-aspire`: a Node.js release in the range the generated
  README states, and `corepack enable` so `yarn` uses the release `package.json` declares. The
  Chronicle-only templates have no frontend.
- **NuGet access.** The project files are generated with floating package references; `cratis new`
  resolves each to the latest release and writes it into the `.csproj`. A failed reference step is
  reported in the summary and leaves that reference floating.

## What the cratis template generates

| Path | Contents |
| --- | --- |
| `MyApp.csproj` | Web SDK project. `Cratis` brings Arc, the Chronicle client, Swagger and the proxy generator; `Cratis.Arc.MongoDB` or `Cratis.Arc.EntityFrameworkCore` reads the projected read models |
| `Program.cs` | `AddCratis` and `UseCratis`, the route setting, Swagger, static files and the fallback to `index.html` |
| `appsettings.json` | Chronicle connection and event store, Arc route settings, read-model store |
| `MyAppDbContext.cs` | SQL choices only: a read-only Entity Framework Core context over the projected tables |
| `SomeModule/SomeFeature/Registration` | Command `Register`, event `Registered`, reactor that logs `Registered: <name>` |
| `SomeModule/SomeFeature/Listing` | Read model `Listing` projected from `Registered`, observable query `AllListings` |
| `SomeModule/SomeFeature/SomeId.cs`, `SomeName.cs` | The event source id and a `ConceptAs<string>` value |
| `*.ts` and `index.ts` beside the `.cs` files | Generated TypeScript proxies the frontend imports |
| `.frontend/`, `App.tsx`, `Home.tsx`, `package.json` | Vite and React shell; `yarn build` writes to `wwwroot/` |
| `docker-compose.yml` | Chronicle development image, Aspire dashboard, the database container of the choice |

`Program.cs` with the default MongoDB choice:

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.AddCratis(
    configureChronicleBuilder: chronicle => chronicle.WithCamelCaseNamingPolicy(),
    configureArcBuilder: arc => arc.WithMongoDB(configureMongoDB: mongo => mongo.WithCamelCaseNamingPolicy()));

// Paired with CratisProxiesSegmentsToSkip in MyApp.csproj.
builder.Services.PostConfigure<ArcOptions>(o => o.GeneratedApis.SegmentsToSkipForRoute = "MyApp".Split('.').Length);
builder.Services.AddControllers();
builder.Services.AddMvc();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => options.AddConcepts());

var app = builder.Build();
app.UseRouting();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseWebSockets();
app.MapControllers();
app.UseCratis();
app.UseSwagger();
app.UseSwaggerUI();
app.MapFallbackToFile("/index.html");
await app.RunAsync();
```

`AddCratis` registers Arc, the Chronicle client and identity in one call, and `UseCratis` activates them.
Keep `UseWebSockets`: Arc does not add it, and observable queries stream to the frontend over
WebSockets. The client connects to the Chronicle container; nothing runs an event store inside the
backend. The event store, and the MongoDB database, is named after the project with dots, spaces and
other characters a store name cannot hold removed (`My.App` becomes `MyApp`).

Routes come from namespaces. These settings must stay in step, or the generated proxies call routes
the backend does not serve:

| Setting | Where | Effect |
| --- | --- | --- |
| `CratisProxiesSegmentsToSkip` | `.csproj`, derived from `RootNamespace` | Proxies drop the root namespace from routes |
| `GeneratedApis.SegmentsToSkipForRoute` | `Program.cs`, the project name's segment count | The backend drops the same segments |
| `CratisProxiesSkipCommandNameInRoute` = `true` | `.csproj` | Proxies omit the command name |
| `Cratis:Arc:GeneratedApis:IncludeCommandNameInRoute` = `false` | `appsettings.json` | The backend omits it too |
| `Cratis:Arc:GeneratedApis:RoutePrefix` = `api` | `appsettings.json` | Every command and query route starts with `/api` |

So `MyApp.SomeModule.SomeFeature.Registration.Register` is served at
`/api/some-module/some-feature/registration`, and the query `AllListings` at
`/api/some-module/some-feature/listing/all-listings`. Other project settings:
`CratisProxiesOutputPath` (the project folder), `CratisProxiesUseSourceFileAsOutputFile` (`Registration.cs`
produces `Registration.ts`) and `CratisProxiesSkipOutputDeletion` (see Gotchas).

`CratisReadProtection` is `On` in the scaffold. Supported decision reads, such as Chronicle read-model
parameters in a command handler, are read fresh and can guard the append: if an intervening event
matches the guard, the append is rejected and the command writes nothing. `Measure` records without
enforcing, `Off` leaves those parameters unguarded, and any other value fails the build.

## Run

From `MyApp`, after Chronicle reports `Healthy`:

```sh
yarn install
dotnet build
dotnet run
```

- `yarn install` is needed when the summary reported the install as declined.
- Every build regenerates the proxies, so build after changing a command or query and before starting
  Vite. `dotnet run` builds first.
- The backend listens on `http://localhost:5000`; Swagger is at `http://localhost:5000/swagger`.
- `yarn dev` in a second terminal serves `http://localhost:9000` and forwards `/api`, `/.cratis` and
  `/swagger` to `http://localhost:5000`. If the backend listens elsewhere, for example through `--urls`
  or `ASPNETCORE_URLS`, change the proxy targets in `.frontend/vite.config.ts`.
- Without Vite: `yarn build` writes the frontend to `wwwroot/`, and the backend serves it on
  `http://localhost:5000`.

## Smoke check

In the browser: open `http://localhost:9000`, choose **Demo**, **Register** a disposable name, and see it
in the list; the backend logs `Registered: <name>`.

Without a browser, with the backend running:

```sh
curl -s -X POST http://localhost:5000/api/some-module/some-feature/registration \
  -H 'Content-Type: application/json' -d '{"name":"Smoke test"}'
curl -s http://localhost:5000/api/some-module/some-feature/listing/all-listings
```

The command returns a command result with `"isSuccess":true`. A plain `GET` of the observable query
returns its current result once, with the read models in `data`. Projection is eventually consistent:
if the name is missing, repeat the query. A failed command lists the cause in `validationResults` or
`exceptionMessages`.

## Databases

| Choice | Read-model package | `AddCratis` configuration | Read models live in |
| --- | --- | --- | --- |
| `mongodb` | `Cratis.Arc.MongoDB` | `WithMongoDB` and the camel-case naming policy on both Chronicle and MongoDB | Database `MyApp` on `Cratis:MongoDB:Server` (`mongodb://localhost:27017`) |
| `postgresql`, `mssql` | `Cratis.Arc.EntityFrameworkCore` | `WithEntityFrameworkCore` with `ConnectionStrings:Cratis`; no camel-case policy | Database `chronicle+MyApp` in the `database` container |
| `sqlite` | `Cratis.Arc.EntityFrameworkCore` | As above | File `chronicle-data/chronicle+MyApp.db` in the project folder |

With the SQL choices, `Cratis:Chronicle:DefaultSinkTypeId` is `SQL`, so Chronicle projects read models
into tables named after the pluralized read-model type, with a column per property. The backend reads
them through `MyAppDbContext`, which derives from `ReadOnlyDbContext`; Arc discovers and registers it, so
there is no `AddDbContext` call. Each new read model needs a `DbSet` and its table mapping there:

```csharp
public class MyAppDbContext(DbContextOptions<MyAppDbContext> options) : ReadOnlyDbContext(options)
{
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<OpenTicket> OpenTickets => Set<OpenTicket>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Listing>().ToTable("Listings");
        modelBuilder.Entity<OpenTicket>().ToTable("OpenTickets");
    }
}
```

A query then returns `dbContext.OpenTickets.Observe()`; with MongoDB it takes
`IMongoCollection<OpenTicket>` and returns `collection.Observe()`, with no extra registration.

## Aspire

`cratis new cratis-aspire --language csharp -n MyApp` creates a solution with three projects:

| Project | Role |
| --- | --- |
| `MyApp` | The backend and frontend, laid out like the `cratis` template; `package.json` and `.frontend/` live here |
| `MyApp.Composition` | The Aspire app host: starts Chronicle (resource `chronicle`), the database container for PostgreSQL or SQL Server, and the backend (resource `backend`), and hands the backend its Chronicle and read-model connection settings |
| `MyApp.Infrastructure` | `AddServiceDefaults` (Cratis OpenTelemetry, health checks, service discovery, HTTP resilience) and `MapDefaultEndpoints` (`/health` and `/alive` in Development) |

There is no Compose file and no `--packageManager` parameter. Install the frontend dependencies and
run the app host from the solution folder:

```sh
cd MyApp && yarn install && cd ..
dotnet run --project MyApp.Composition
```

Open the dashboard link printed by the app host. Wait for Chronicle, the backend and the database
resource (if present) to be running; inspect their logs there if startup stalls. For the frontend,
run `yarn dev` in the `MyApp` project folder. Vite forwards to `http://localhost:5000`; if the backend
listens elsewhere, align the Vite targets with its listening address. Run the Demo registration and
list smoke check as for `cratis`.

- Start the backend only through the app host: its `appsettings.json` has no Chronicle connection
  string, because the app host supplies it.
- Telemetry is exported only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set, which Aspire does for every
  project it starts.
- The app host adds no data volumes, so events and read models do not outlive the containers it
  starts. With SQLite, Chronicle writes to `chronicle-data` next to the solution, which survives.

## Chronicle only

Both templates use the Chronicle .NET client directly, without Arc, a frontend or proxies. The
`--database` choice changes only Chronicle's storage in `docker-compose.yml`; the code is the same for
every choice. Start Chronicle with `docker compose up -d` and wait for `Healthy` as in the default
path. Then run the smoke check for the template you selected:

- **`cratis-chronicle-console`:** `dotnet run` in a terminal. The program creates a `ChronicleClient`
  with the development connection, appends a `TestEvent` to the event store named after the project,
  and the reactor prints `Received event with message: Hello world!`. It then waits for a key, which
  fails when input is redirected, so run it in an interactive terminal. Each run appends another event.
- **`cratis-chronicle-web`:** `AddCratisChronicle` reads `Cratis:Chronicle:ConnectionString` and
  `Cratis:Chronicle:EventStore` from `appsettings.json`; `UseCratisChronicle` activates the client. Run
  `dotnet run` and wait for the host to report its listening address. At that address, `GET /`
  appends a disposable event; query `GET /projection` until the new event's source appears in the
  projected `TestProjection` instances with `Hello, Chronicle!`. The demo appends on `GET` for
  convenience; use `POST` for state-changing routes in the real application.

## Gotchas

- **Keep `CratisProxiesSkipOutputDeletion` set to `true`.** The proxy output folder is the project
  folder, and without this setting the generator deletes its output folder before writing.
- Never edit the generated `.ts` and `index.ts` proxies; each build overwrites them.
- Change `RootNamespace` and the project name in `Program.cs`'s segment count together; see the route
  table above.
- The Chronicle connection string in `appsettings.json` uses the development client of the development
  image. Use `cratis-platform-configure-environment` for any shared or production environment.
- The SQLite connection string is a relative path; run the backend from the project folder.
- `chronicle-data/` and `wwwroot/` are ignored by Git; do not commit them.

## Not supported in this SDK

- **A one-terminal run script** (the Kotlin and Java scaffolds have one): run Chronicle, the backend and
  Vite as in Run, or use `cratis-aspire`, whose app host starts Chronicle, the database and the backend
  with one command.
- **`--packageManager` on `cratis-aspire`:** install the frontend in the `MyApp` project folder with the package
  manager you use, and use its dev command in place of `yarn dev`.
- **A target framework other than the template's single `Framework` choice:** install the matching .NET
  SDK rather than retargeting the scaffold.

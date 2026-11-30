# Aspire AppHost for several Cratis services

## Contents

- The AppHost
- Service settings
- Avoid host-process port collisions
- What each line is for
- Variations
- Chronicle hosting API catalog

## The AppHost

The default: one development-image kernel whose bundled MongoDB replica set also serves
the services' read models. This is the shape Stage renders into `Source/Composition`.
Install `Cratis.Chronicle.Aspire` in the AppHost only, and reference each service project
from the AppHost. Resolve HTTP and Orleans port collisions below before running both projects.

```csharp
// Source/Composition/Program.cs
using Cratis.Chronicle.Aspire;

var builder = DistributedApplication.CreateBuilder(args);

var chronicle = builder
    .AddCratisChronicle()
    .WithEndpoint(targetPort: 27017, name: "mongodb");

var grpc = chronicle.GetEndpoint("grpc");
var mongoDB = chronicle.GetEndpoint("mongodb");
var kernel = ReferenceExpression.Create(
    $"chronicle://chronicle-dev-client:chronicle-dev-secret@{grpc.Property(EndpointProperty.Host)}:{grpc.Property(EndpointProperty.Port)}");
var readModels = ReferenceExpression.Create(
    $"mongodb://{mongoDB.Property(EndpointProperty.Host)}:{mongoDB.Property(EndpointProperty.Port)}/?directConnection=true");

builder.AddProject<Projects.Ordering>("ordering", options => options.ExcludeLaunchProfile = true)
    .WithHttpEndpoint(port: 5101)
    .WithReference(chronicle)
    .WithEnvironment("Cratis__Chronicle__ConnectionString", kernel)
    .WithEnvironment("Cratis__MongoDB__Server", readModels)
    .WaitFor(chronicle);

builder.AddProject<Projects.Billing>("billing", options => options.ExcludeLaunchProfile = true)
    .WithHttpEndpoint(port: 5102)
    .WithReference(chronicle)
    .WithEnvironment("Cratis__Chronicle__ConnectionString", kernel)
    .WithEnvironment("Cratis__MongoDB__Server", readModels)
    .WaitFor(chronicle);

builder.Build().Run();
```

Done when the dashboard shows `chronicle`, `ordering` and `billing` running and each
service connects to the host and port shown for `chronicle`'s `grpc` endpoint.
The example declares the services' HTTP endpoints instead of importing launch
profiles. If existing launch profiles or Kestrel settings already define the
endpoints, configure those to avoid collisions rather than adding duplicates.

## Service settings

Each service names its own store and read-model database in its own settings, and keeps
the localhost addresses of the kernel-only Compose file, so it behaves the same when
started outside the AppHost:

```json
{
  "Cratis": {
    "Chronicle": {
      "EventStore": "Ordering",
      "ConnectionString": "chronicle://chronicle-dev-client:chronicle-dev-secret@localhost:35000"
    },
      "MongoDB": { "Server": "mongodb://localhost:27017/?directConnection=true", "Database": "Ordering" }
  }
}
```

The AppHost's variables replace both addresses with the ones Aspire assigned; the
database stays the store name because the kernel writes the store's read models there.

## Avoid host-process port collisions

`AddProject` launches host processes. Stage's backend scaffold calls
`AddCratisChoreography` with localhost clustering; Orleans defaults to silo port 11111
and gateway port 30000 for every service process. Separate HTTP bindings do not isolate
those ports. Give each service a distinct HTTP address, and in the service's unmanaged
`Customizations/Program.cs` implement the scaffold's `ConfigureServices` partial hook to
assign distinct silo and gateway ports. For Billing, for example (Ordering can keep
its default pair if free):

```csharp
using Orleans.Configuration;

public partial class Program
{
    static partial void ConfigureServices(WebApplicationBuilder builder) =>
        builder.Services.PostConfigure<EndpointOptions>(endpoints =>
        {
            endpoints.SiloPort = 11112;
            endpoints.GatewayPort = 30001;
        });
}
```

Use other free pairs for additional hosts, including any other silos running on the
machine. Alternatively, use isolated service containers with their silo and gateway
ports unpublished. Set `CratisChoreographyOptions.Enabled` to `false` in a service's
host registration only if it uses no Choreography jobs, event-sourced state machines or
workflows; do not leave dependent registrations active. Preserve scaffold customizations
before a full re-render.

## What each line is for

- **`AddCratisChronicle()`** adds the resource `chronicle` with one `grpc` endpoint on
  container port 35000. Run mode selects the development image; publish mode selects
  the production image; see `cratis-chronicle-deploy-kernel` for storage and certificates.
- **`WithEndpoint(targetPort: 27017, name: "mongodb")`** exposes the bundled replica set.
  `directConnection=true` keeps the driver on the address Aspire gives instead of the
  member's advertised `localhost:27017`, which only resolves inside the container.
- **`Cratis__Chronicle__ConnectionString`** carries the assigned address and the
  development credentials, and outranks the service's settings file. .NET services and
  Node Arc hosts read this key directly; a service on another SDK reads it from its
  environment and passes it to its client. See that SDK's connection guidance for
  the local self-signed certificate. For a trusted server certificate, the .NET
  client uses `skipTlsValidation=false` to require verification.
- **`WithReference(chronicle)`** records the dependency in the dashboard and sets
  `ConnectionStrings__chronicle` (`chronicle://host:port`, no credentials). The .NET
  client falls back to it only while no `Cratis:Chronicle:ConnectionString` is set,
  which is why the explicit variable is the default.
- **Store name in the service, not the AppHost.** A .NET host without one derives a
  name from its program identifier or entry assembly; cross-store subscriptions need
  the stable name the services agreed on.
- **`WaitFor(chronicle)`** waits for Running and, if registered, passing health checks.
  `AddCratisChronicle` adds an endpoint, not a health check. The client reconnects on its own.
- **Non-.NET services** are added as containers or executables with the same two
  variables and `WaitFor(chronicle)`.

## Variations

- **Reference only**, when every service is .NET and none sets
  `Cratis:Chronicle:ConnectionString`: drop the connection-string variable and keep
  `WithReference(chronicle)` only for the local development kernel, where the client
  can use the built-in development credentials. For a resource not named `chronicle`, the service calls
  `AddCratisChronicleUsingConnectionString("<resource name>")`; that name selects the
  connection string, not the event store.
- **Fixed kernel address** (the CLI default, a bookmarked Workbench): pin the host port
  with `chronicle.WithEndpoint("grpc", endpoint => endpoint.Port = 35000);`. Only one
  such AppHost or kernel can then run at a time.
- **Gate on kernel readiness**, when a service cannot tolerate starting before Chronicle
  is ready. Configure a server PFX issued by a CA trusted by the AppHost process, with a
  SAN for the probe endpoint's host (normally `localhost`). Keep TLS enabled. The generated
  self-signed certificate changes on restart and is not suitable for a trusted probe.
  Replace the Chronicle registration in The AppHost with the following (provide the PFX
  path and password from local configuration, not source control):

  ```csharp
  var chronicle = builder
      .AddCratisChronicle(configure: storage => storage.WithTlsCertificate(pfxPath, pfxPassword))
      .WithEndpoint(targetPort: 27017, name: "mongodb")
      .WithEnvironment("Cratis__Chronicle__Health__Port", "8080")
      .WithEnvironment("Cratis__Chronicle__Health__Exclusive", "true")
      .WithHttpsEndpoint(targetPort: 8080, name: "readiness")
      .WithHttpsHealthCheck("/health/ready", endpointName: "readiness");
  ```

  Keep `WaitFor(chronicle)` on the services. Use a dedicated HTTPS endpoint rather than
  probing the `grpc` endpoint as HTTP: its Aspire metadata is HTTP but the kernel listener
  is TLS. If the AppHost reports an unhealthy probe, check the mapped HTTPS address, CA
  trust and certificate host name; do not bypass verification.
- **Keep data across runs.** Aspire replaces the kernel container on every run, and the
  bundled database lives in the container's `/data/db` and `/data/configdb`. Add
  `.WithVolume("chronicle-data", "/data/db").WithVolume("chronicle-config", "/data/configdb")`
  to the resource when local data must survive a restart of the AppHost.
- **Separate replica set**, when the database must be its own resource (inspected, kept
  or replaced independently of the kernel). `WithMongoDB` changes only the kernel's
  storage, so also select the slim image or the bundled set still starts:

  ```csharp
  var mongo = builder.AddCratisChronicleMongoDB();
  var chronicle = builder
      .AddCratisChronicle(configure: storage => storage.WithMongoDB(mongo))
      .WithImageTag(ChronicleContainerImageTags.DevelopmentSlimTag);
  // per service: .WithEnvironment("Cratis__MongoDB__Server", mongo.Resource.ConnectionStringExpression)
  ```

  Drop the `mongodb` endpoint from the default; the services' read-model server is now
  `mongo`. Aspire's own `AddMongoDB` starts a standalone server, which Chronicle cannot
  use. Remove the image-tag override before publishing so publish mode selects the
  production image.

## Chronicle hosting API catalog

- `AddCratisChronicle(name, configure)`: create the kernel resource; name it differently only to distinguish it, and use the optional callback to configure the container.
- `AddCratisChronicleMongoDB(name, imageTag)`: add the `<name>-server` replica-set container and return a connection-string resource with `directConnection=true`; the name and MongoDB image tag are optional overrides.
- `WithMongoDB(resource)`: select a MongoDB replica-set connection resource for kernel storage.
- `WithPostgreSql(resource)`: select a PostgreSQL connection resource for kernel storage.
- `WithMsSql(resource)`: select a SQL Server connection resource for kernel storage.
- `WithSqlite(connectionString)`: select SQLite kernel storage; mount its file location if it must persist.
- `WithTlsCertificate(path, password)`: mount a server PFX for a trusted TLS listener; omit the password for an unprotected PFX.
- `WithEncryptionCertificate(path, password)`: mount a PFX for the kernel's encryption certificate configuration; omit the password for an unprotected PFX.
- `WithHashiCorpVault(endpoint, token)`: use a Vault resource endpoint for compliance encryption keys, with a token provided securely.
- `WithAzureKeyVault(uri)`: use Azure Key Vault for compliance encryption keys with the kernel's Azure identity.
- `IChronicleAspireBuilder.ResourceBuilder`: use the underlying Aspire builder when the callback has no wrapper for a container setting.
- `ChronicleResource.GrpcEndpoint`, `ConnectionStringExpression` and `DefaultGrpcPort`: resolve the assigned endpoint, obtain its credential-free connection URI, or refer to the default internal port.
- `ChronicleContainerImageTags`: use the built-in image, tag, endpoint, environment-variable and certificate-path constants when customizing the resource.

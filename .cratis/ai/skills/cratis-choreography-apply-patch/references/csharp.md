# Patching in C#

## Contents

- Write a patch
- Turn patching on in a co-hosted silo
- Turn patching on when you configure Orleans yourself
- Patching options
- Patch storage
- Specify a patch

Names such as `Greetings`, `SeedGreetings` and `RenameStatusField` are illustrative. Patching needs the `Cratis.Choreography` package, `Cratis.Choreography.Storage` for in-memory patch storage, and `Cratis.Choreography.Storage.MongoDB` or `Cratis.Choreography.Storage.Sql` for durable storage.

## Write a patch

```csharp
using Cratis.Choreography.Patching;
using MongoDB.Bson;
using MongoDB.Driver;

public class RenameStatusField(IMongoDatabase database) : ICanApplyPatch
{
    public SemanticVersion Version => new(4, 2, 0);

    public async Task Up()
    {
        // Safe to repeat: documents that already carry the new field are not matched.
        var orders = database.GetCollection<BsonDocument>("orders");
        var filter = Builders<BsonDocument>.Filter.Exists("state") & Builders<BsonDocument>.Filter.Exists("status", false);
        await orders.UpdateManyAsync(filter, Builders<BsonDocument>.Update.Rename("state", "status"));
    }
}
```

- `Version` is a `SemanticVersion`; a string converts implicitly (`public SemanticVersion Version => "4.2.0";`).
- `Name` defaults to `GetType().Name`. Override it only to keep the record when the class must be renamed: `public string Name => "RenameStatusField";`.
- Constructor dependencies come from the silo's services. A patch you registered yourself is used as registered.
- Nothing registers the patch: every non-abstract `ICanApplyPatch` in a loaded assembly is found.

## Turn patching on in a co-hosted silo

```csharp
using Cratis.Choreography.Hosting;
using Cratis.Choreography.Patching;
using Cratis.Choreography.Setup;
using MongoDB.Driver;

var mongo = new MongoClient(builder.Configuration.GetConnectionString("mongo"));

builder.AddCratisChoreography(new CratisChoreographyOptions
{
    Patching = true,
    ConfigurePatching = patching => patching.HostVersion = new SemanticVersion(4, 2, 0)
});

builder.Services.AddCratisChoreographyMongoDBPatchStorage(mongo, options => options.DatabaseName = "my-service-patches");
```

With `Storage = GrainStorageMode.InMemory` the co-hosted silo registers in-memory patch storage itself. With any other storage mode, register an `IPatchStorage`; starting without one fails.

## Turn patching on when you configure Orleans yourself

```csharp
using Cratis.Choreography;
using Cratis.Choreography.Hosting;

builder.Host.UseOrleans(silo =>
{
    // ... clustering and the rest of your silo ...
    silo.Services.AddCratisChoreographySerializers();
    silo.AddCratisChoreographyPatching(patching => patching.MaxWait = TimeSpan.FromMinutes(30));
});
```

`AddCratisChoreographyPatching` applies patches when the silo reaches the `Active` lifecycle stage. To patch at a point of your own startup, register the services without the startup task and call the runner:

```csharp
using Cratis.Choreography.Patching;

builder.Host.UseOrleans(silo => silo.AddCratisChoreographyPatchingServices(patching => patching.HostVersion = "4.2.0"));

var app = builder.Build();
await app.StartAsync();
// ... prepare what the patches rely on ...
await app.Services.GetRequiredService<IPatchRunner>().ApplyPatches();
```

`ApplyPatches` returns when the patch manager has completed. It throws when a patch fails, with `PatchManagerCouldNotRelocate` when the manager stayed on an older host, and with `PatchingDidNotComplete` (holding the last failure) when `MaxWait` ran out. Treat any throw as a failed start.

## Patching options

| Option | Default | Use |
| --- | --- | --- |
| `HostVersion` | The entry assembly's informational version, without build metadata | Set it when the assembly does not carry the version you ship |
| `MaxAttempts` | `5` | Answers of "relocate" before giving up |
| `RelocationDelay` | 1 second, doubling up to 30 seconds | Raise it if an older silo keeps the manager busy longer |
| `MaxWait` | 15 minutes | The longest a host waits in total; keep it, and `SiloMessagingOptions.ResponseTimeout`, above the longest patch |

## Patch storage

```csharp
using Cratis.Choreography.Storage;
builder.Services.AddCratisChoreographyInMemoryPatchStorage();       // tests and local runs only
```

```csharp
using Cratis.Choreography.Setup;
builder.Services.AddCratisChoreographyMongoDBPatchStorage(mongoClient, options => options.DatabaseName = "choreography");
```

MongoDB keeps one document per applied patch in `patches` (keyed by name, with `version` and `appliedAt`) and a `patched` and a `host` document in `patch-versions`. A client registered earlier, for example by the jobs storage, is kept.

```csharp
using Cratis.Choreography.Setup;
using Cratis.Choreography.Storage.Sql.Patching;
using Microsoft.EntityFrameworkCore;

builder.Services.AddCratisChoreographySqlPatchStorage(options =>
    options.OptionsResolver = () => new DbContextOptionsBuilder<PatchesDbContext>().UseNpgsql(connectionString).Options);
```

SQL creates `Patches` and `PatchVersions` itself on first use. The resolver takes no scope or namespace: the record is per store.

Your own storage implements `IPatchStorage` (`Cratis.Choreography.Storage.Patching`): `GetAll`, `Has`, `Save`, `GetPatchedVersion`, `SetPatchedVersion`, `GetHostVersion` and `SetHostVersion`.

## Specify a patch

Construct the patch with its dependencies and call `Up` directly; no silo is needed. Arrange a store that already holds the change, run `Up` twice, and assert the data is unchanged by the second run. To prove the ordering and recording end to end, start a host with in-memory patch storage, as the default path does, and read `IPatchStorage.GetAll()` and `GetPatchedVersion()` afterwards.

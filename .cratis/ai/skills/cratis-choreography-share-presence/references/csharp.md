# Presence backend in C#

Names such as `BoardParticipantResolver`, `ICurrentUser` and `ICurrentTenant` stand for what the application already uses. The hub is in `Cratis.Choreography`; the types are in `Cratis.Choreography.Collaboration` and the registration in `Cratis.Choreography.Hosting`.

## Write the participant resolver

```csharp
using Cratis.Choreography.Collaboration;

public class BoardParticipantResolver(ICurrentUser currentUser, ICurrentTenant currentTenant, IBoardAccess access)
    : ICollaborationParticipantResolver
{
    public async Task<CollaborationParticipant?> Resolve(HttpContext context, string room)
    {
        var user = await currentUser.Get();
        if (user is null || !await access.CanSee(user, room))
        {
            return null;
        }

        return new CollaborationParticipant(
            GroupKey: $"{currentTenant.Id}|{room}",
            UserId: user.Id.ToString(),
            DisplayName: user.FullName,
            HasAvatar: user.HasAvatar);
    }
}
```

Null answers `401`. The resolver is registered as scoped and resolved for each upgrade request.

## Register and map

```csharp
using Cratis.Choreography.Hosting;

builder.Services.AddCratisCollaboration<BoardParticipantResolver>();

var app = builder.Build();
app.UseAuthentication();
app.UseWebSockets();
app.MapCratisCollaboration();
```

Change the path with `AddCratisCollaboration<BoardParticipantResolver>(options => options.Path = "/live/presence")`, and pass the same path to the client.

## Share the roster across replicas

```csharp
builder.Services.AddCratisCollaboration<BoardParticipantResolver>();
builder.Services.AddCratisCollaborationOrleans();
```

`AddCratisCollaborationOrleans` also exists on `ISiloBuilder`. It replaces the local backplane with the Orleans one and registers it as a hosted service. Every replica needs `IGrainFactory`, so a silo or a cluster client, and every replica must make the call. The room grain (`ICollaborationRoomGrain`, keyed by the group key) has no persisted state and needs no grain storage.

## Check it

Connect with any WebSocket client to `/ws/collaboration?room=board-1&sessionId=<any id>` as a signed-in user and send nothing. The first message is the roster:

```json
{ "type": "roster", "userId": "42", "collaborators": [] }
```

A `401` means the resolver returned null for that request; a `400` means the request was not an upgrade or lacked `room` or `sessionId`.

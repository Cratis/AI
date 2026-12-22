# Guided tours: the backend (Cue)

Read this when an application offers narrated guided tours and must remember who has taken one. Cue is the guided-tour part of Showrunner. Its backend records what each signed-in person has done with a tour (started, last position, finished, offer dismissed): it holds no script and plays nothing. The player and the tour scripts live in the React frontend, see `typescript-guided-tours.md`.

The application must already be an Arc application with a Chronicle event store.

## Register

Reference `Cratis.Showrunner.Cue` and call `AddCue` next to `AddCratis`:

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.AddCratis();
builder.AddCue(cue => cue.Tours = ["order-desk", "month-end"]);
```

`CueOptions.Tours` lists the tour names the application accepts. Always list them: with an empty list every name is accepted, and a client can fill a person's history with tours that do not exist.

## How it behaves

- **`StartTour` command.** The frontend sends it when a person starts a tour. It appends `TourStarted` once per person and tour; starting the same tour again appends nothing.
- **Progress commands.** `ReportTourPosition` keeps the last chapter and zero-based line, `FinishTour` records the first finish, and `DismissTour` records the first time the person closes the offer. The first two start the tour if needed; `DismissTour` does not. Repeats append nothing, and a position reported after the finish does not undo it.
- **Refusals.** A tour name that is empty or not in `Tours` is refused with a validation message. A caller who is not signed in is refused.
- **`StartedTour.ByMe` query.** Observable; gives each tour's `id`, `started`, `finished`, `dismissed` and optional `position` for the signed-in person and updates as they change, so a tour started or dismissed on one device stops being pointed at on the others. A dismissed tour can be listed with `started: false`, so do not treat every entry as started.
- **Tour names are identity.** Renaming a tour makes every person look as if they never started it. Chapter ids are part of stored positions.
- **Personal data.** `TourStarted` carries the tour name and the person's subject, marked as personal data with the person as compliance subject. Its event source is `cue-viewer-` plus a one-way hash of the subject. The other three events, `TourPositionReached`, `TourFinished` and `TourDismissed`, use the same event source and compliance subject and carry no personal data. An erasure request for the person erases what Cue recorded.

## Extension points

| Type | Use |
| --- | --- |
| `ISignedInViewer` (`IsSignedIn`, `Subject`) | Cue identifies a person by the `sub` claim, or the name identifier when there is none. Register your own implementation **before** `AddCue` when the application identifies people by something else; return a stable value. |
| `IViewerTours` | Inject it to read a person's history on the server: `var started = await tours.Of(subject); started.Has("order-desk")`. |
| `IViewerTourProgress` | Inject it to read position, finish and dismissal too: it gives a `ViewerProgress`, whose `For(tour)` returns the progress for one tour, or nothing without history. |

```csharp
builder.Services.AddTransient<ISignedInViewer, MyViewer>();
builder.AddCue(cue => cue.Tours = ["order-desk"]);
```

## Verify

Start a tour as a signed-in person: `TourStarted` appears once in the event store, and a second start adds nothing. Start a tour whose name is not in `Tours`: the command is refused.

# Guided tours: the React player (Cue)

## Contents

- Default path
- How it behaves
- Catalog
- Voice
- Verify

Read this when a React frontend plays narrated guided tours. Cue plays a script like a short video over a surface the application draws: narration with subtitles, a chapter list, a pointer and callouts, and an optional written version of each chapter. It needs the Cue backend registered in the application (`csharp-guided-tours.md`) and a frontend that already uses Arc and Cratis Components.

## Default path

1. Install `@cratis/showrunner.cue.react` and `@cratis/showrunner.cue` (the generated proxies for the backend). `@cratis/arc`, `@cratis/arc.react`, `@cratis/components` and `@cratis/fundamentals` are peer dependencies. Keep the two Cue packages on the same release as the backend package.
2. Import `@cratis/showrunner.cue.react/styles` once, after the Cratis Components stylesheets.
3. Mount `CueProvider` once inside `<Arc>`, near the root, and give it a voice.
4. Write the tour as data, play it with `TourOverlayShell`, and start it from a button that uses `useTourNudge`.

```tsx
import { Arc } from '@cratis/arc.react';
import { CratisComponentsProvider } from '@cratis/components';
import { CueProvider, createHttpSpeech } from '@cratis/showrunner.cue.react';
import { ReactNode } from 'react';

// Create the voice once, outside any component.
const speech = createHttpSpeech({ speakUrl: '/api/speech', availableUrl: '/api/speech/available' });

export const AppShell = ({ children }: { children: ReactNode }) => (
    <CratisComponentsProvider>
        <Arc>
            <CueProvider speech={speech}>{children}</CueProvider>
        </Arc>
    </CratisComponentsProvider>
);
```

```tsx
import { TourOverlayShell, TourSection, useTourNudge } from '@cratis/showrunner.cue.react';
import { useState } from 'react';

const orderDeskTour: TourSection[] = [
    {
        id: 'welcome',
        title: 'Welcome',
        chapters: [
            {
                id: 'the-desk',
                title: 'The desk',
                summary: 'What the order desk is for.',
                steps: [
                    { narration: 'This is the order desk. Every order lands here first.', stage: 0 },
                    { narration: 'Each order is a card. The newest sits on top.', stage: 1 }
                ]
            }
        ]
    }
];

const writtenChapters = { 'the-desk': 'The order desk is where every order starts.' };

export const OrderDeskTour = () => {
    const [isPlaying, setIsPlaying] = useState(false);
    const { isNudgeShown, recordStart } = useTourNudge('order-desk');

    const start = () => {
        recordStart();
        setIsPlaying(true);
    };

    return (
        <>
            <button type='button' onClick={start}>
                {isNudgeShown ? 'Start here: take the tour' : 'Take the tour'}
            </button>
            {isPlaying && (
                <TourOverlayShell sections={orderDeskTour} selfPacedContent={writtenChapters} onClose={() => setIsPlaying(false)}>
                    {playback => <p>The desk has {playback.step?.stage ?? 0} cards on it.</p>}
                </TourOverlayShell>
            )}
        </>
    );
};
```

The tour name passed to `useTourNudge` must be one the backend accepts.

## How it behaves

- **Stage.** Cue draws no stage. The function child of `TourOverlayShell` draws it from the playback (`step`, `timeMs`, `isPlaying`, `chapterIndex`, `sectionIndex` and the controls). `stage` is a number whose meaning is yours; steps are cumulative, and seeking back shows the stage as it was.
- **Time.** A narrated step lasts as long as its line takes to say. Give `durationMs` only to a step with empty narration, such as a pause. Write narration to be heard: short sentences, no abbreviations.
- **Voice.** Without `speech` on the provider, or when the service is unavailable, the tour plays silently with subtitles. A line that fails does not stop the tour; the voice button offers to try again. Browsers allow sound only after a user gesture; the overlay's play and voice buttons unlock it.
- **Nudge.** `isNudgeShown` is true only after the person's history has loaded and shows they have neither started the tour nor dismissed its offer, so a button never points and then withdraws. `recordStart` records the first start only; `recordDismissal()` hides the nudge at once and records the dismissal. Pass a second argument, `useTourNudge('order-desk', hasDoneTheWork)`, to suppress the nudge for another reason.
- **Closing.** Escape or the close button calls `onClose`.
- **Progress.** `TourOverlayShell` does not record position or finish. A player of your own resumes across devices with `useCueTours`: wait for `isLoaded`, read `positionIn(tour)`, fall back to the first step when the saved position is missing or no longer in the script, then call `recordPosition` as it moves and `recordFinish` at the end.

## Catalog

| Item | Use |
| --- | --- |
| `TourSection` | `id`, `title`, `chapters` |
| `TourChapter` | `id` (unique across the script; keys the written chapter), `title`, `summary`, `steps` |
| `TourStep` | `narration`, `stage`, optional `camera`, `gesture`, `callout`, `durationMs` |
| `camera` | `{ x, y, zoom }` on a pannable board; omitted, the camera stays where it was |
| `gesture` | `{ x, y, clicks, dragTo?, space? }`: moves the pointer, presses, or drags to `dragTo`. Draw it with `TourPointer` |
| `callout` | `{ x, y, text, space? }`: a label shown while the step plays. Draw it with `TourCalloutBubble` |
| `space` | `world` (default; board coordinates, follows the camera), `screen` (pixels from the board's top left), `editor` (pixels from the center of the open space), `toolbar` (pixels from the left edge and the vertical center) |
| `selfPacedContent` | A record from chapter id to Markdown; the transport then offers to read at one's own pace. `resolveTourMedia(markdown, mediaUrls)` replaces relative media paths with bundled addresses |
| `useCueTours()` | When `useTourNudge` is not enough: `isLoaded`, `hasStarted(tour)`, `hasFinished(tour)`, `hasDismissed(tour)`, `positionIn(tour)`, `recordStart(tour)`, `recordPosition(tour, chapter, line)`, `recordFinish(tour)`, `recordDismissal(tour)` |
| `CueProvider` `labels` | Your texts for the overlay's buttons (`close`, `play`, `pause`, `previousChapter`, `nextChapter`, `chapters` and the rest of `CueLabels`); those left out stay English. Narration and titles are translated by writing the script in that language |
| `CueProvider` `stageBoundary` | Your own error boundary component around the stage. By default a stage that fails to draw shows a small panel with a retry button and the transport keeps working |
| CSS properties | `--cue-viewport-top` (where the tour's layer starts below the top of the window, default `0`) and `--cue-z-index` (default `9999`). Colors follow the `--cratis-*` tokens |

## Voice

`createHttpSpeech` posts each line as JSON `{ "text": "…" }` to `speakUrl` and plays the audio in the response.

| Option | Meaning |
| --- | --- |
| `speakUrl` | Required |
| `availableUrl` | Optional; asked once with `GET`, must answer `{ "available": true }`. Left out, speech is taken to be available |
| `body` | Builds the request body when the service needs more than the text, such as the voice or speed |
| `headers` | Sent with every request |
| `credentials` | Defaults to `include`, so a service behind the application's own sign-in works |
| `cacheSize` | Lines kept for replay; default 24 |

Never put a secret API key in `headers`: put the speech service behind an endpoint of the application and let that endpoint hold the key.

For a service that streams or has its own audio pipeline, pass your own `CueSpeechConfiguration`: a `useSpeech` hook returning a `CueSpeech` (`isAvailable`, `isPreparing`, `isSpeaking`, `hasError`, `speak(text)`, `prefetch(text)`, `stop()`) and optionally `unlock`. Report `isPreparing` and `isSpeaking` truthfully: the tour treats a line as finished when it was heard preparing or speaking and neither is true any more.

## Verify

Start the tour: the first line is spoken and shown as a subtitle. Reload: the button no longer nudges. Remove the voice: the tour still plays with subtitles.

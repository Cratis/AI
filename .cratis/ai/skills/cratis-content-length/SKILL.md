---
name: cratis-content-length
description: Use when choosing how long a content piece should be, which vehicle carries it (post, maintained documentation, article, tutorial, video, newsletter, release note), whether a draft fits its channel's limits, where to split or cut long work, or when reviewing a batch whose lengths have converged. Not for writing a feed post's opening or choosing its media (use cratis-social-feed-post) or planning distribution (use cratis-developer-marketing).
license: MIT
---

# Content length

## Contents

- How length is decided
- When to use this skill
- Default path
- Capability catalog
- Stop conditions

## How length is decided

Most length advice starts from a number and works backward: a post should be 1,300
characters, an article 2,000 words, and the draft is stretched or trimmed until it fits. The
numbers usually come from someone else's audience, and they measure engagement rather than
whether anyone could use what they read.

Start from the reader instead. Someone opened this piece to do something: decide whether a
tool fits, run a command, understand why a replay failed, find out what changed in a release.
The piece is long enough when that reader can do it. Past that point each sentence costs
them attention. Short of it, they go somewhere else to finish.

Three things follow:

- **A short piece carries one idea.** If it needs a second idea to make sense, it is a longer
  piece or two pieces.
- **The evidence caps the length.** One observation won't carry a 2,000-word essay without
  padding, and a migration with four required steps won't fit in a 400-character post.
- **The vehicle sets the unit and the band.** A short post, document, article, tutorial, video
  or release note each counts in its own unit, and the channel counts that unit its own way.

Separate **hard acceptance rules** (which can include minimums, maximums and eligibility
conditions) from **soft triggers** (editorial points for reviewing navigation and completeness).
An upload allowance is a hard maximum, never a target. Feeds also truncate long text behind
a "see more" fold, so most readers see only the opening.

Pilot bands are editorial starting points, not proven optima.
Use [length evidence and platform limits](references/length-evidence.md) to find official
requirements, check a claim's evidence, or assess whether it transfers to another audience
or format.

## When to use this skill

Use it before drafting any piece, when a draft lands outside its band, when a piece won't fit
its channel, and when reviewing a batch for lengths that have converged.

Use something else for the neighboring decisions:

- `cratis-social-feed-post`: the opening before the fold, media choice and branding of a feed
  post.
- `cratis-writing-voice-and-cadence`: structural sameness beyond length, and the check that
  every identifier, number and qualifier survives a cut.
- `cratis-release-notes`: the split between an exact-version release note, a migration guide
  and an announcement.
- `cratis-discoverability`: search and discoverability.
- `cratis-developer-marketing`: distribution planning and metric definitions.

Length is not a way to infer authorship, search ranking or readership.

## Default path

1. **Name the reader's job in one sentence.** "Tell which inspection status allows a retry"
   is a job. "Raise awareness of inspections" gives you no way to tell when the piece is done.
   These names are illustrative. If you can't say what the reader can do at the end, ask the owner.
2. **Choose the vehicle for that job.** Use maintained documentation for an answer readers
   need to find and rely on again, a tutorial when they need to learn by doing, and a feed post
   for a timely, self-contained point. A single distinction can be any of these; count ideas and
   steps to size the piece, not to choose its home. Name the vehicle and why it suits the job;
   see Pilot bands by type for other vehicles.
3. **Draft to the job, not the band.** Keep just the ideas, evidence and steps the reader needs.
   Check that the intended result is reachable, including any required step, version or limit.
4. **Check every hard acceptance rule before comparing with the band.** Check the current
   composer or platform documentation for the exact channel, account, format and upload route.
   Check the actual draft and assets in all required units without uploading. For example,
   150 copies of 👨‍👩‍👧‍👦 are 150 graphemes but 3,750 UTF-8 bytes: inside Bluesky's pilot band,
   yet over its byte limit. If a rule fails, repair and recheck, or change vehicle or split.
   For excess length, use the Cut order. If a rule cannot be verified, flag it for the owner
   rather than calling the draft publishable.
5. **Compare with the editorial band, if any, only after the hard checks pass.** If outside
   the band, record why in one sentence. Past a soft trigger, review navigation and
   completeness; keep the piece together when the task justifies it.
6. **Record the measured length in each counting unit, the type and the account if applicable.**
   Batch review and measurement use these records.

## Capability catalog

### Ceiling kinds

| Kind | What it means | What to do |
| --- | --- | --- |
| Platform acceptance rule | A hard condition for acceptance | Fix the failing condition or change vehicle or split; recheck before comparing with the band |
| Soft trigger | An editorial review point | Review navigation and completeness; keep together when the task justifies it, and record why |
| Upload allowance | A hard maximum for media | Check it, but never use it as an editorial target |

### Units by channel

Count in the channel's units, not ordinary string length. Use the channel's counter where
available, and check any units it doesn't show separately.

| Channel or vehicle | Unit | How it counts |
| --- | --- | --- |
| LinkedIn post | Characters | Spaces, emoji and line breaks count, as third parties report; check the composer |
| X post | Weighted characters | The default weight is 2; weight-1 ranges include common letters and punctuation. Emoji sequences weigh 2 and detected URLs count 23. Use the composer for the exact count |
| Bluesky post | Graphemes and UTF-8 bytes | Two separate limits; check both |
| Mastodon post | Characters | The limit is set per instance; every link counts 23; a mention counts only its username, not the domain |
| Document post | Pages | One idea per page; count pages as part of the post's length |
| Video | Seconds or minutes | Running time |
| Maintained documentation, article, tutorial, newsletter, announcement | Words | Body text; use task completeness rather than word count for maintained documentation |
| Release note | Sentences per change | One or two per change |

### Pilot bands by type

| Type | Pilot target | Limits and review triggers | Shorter when / longer when |
| --- | --- | --- | --- |
| LinkedIn personal post | 500–1,300 characters for one point; 1,300–2,500 for an account with evidence | 3,000 characters, platform limit | One distinction / a real example, method or counterargument |
| LinkedIn company page post | 400–1,200 characters | 2,000 soft trigger; member posts allow 3,000, so check the Page composer for its limit | An update that points to a doc / scope or evidence the claim needs |
| LinkedIn document | 5–9 legible pages, one idea per page | 12 pages, soft split trigger; hard maxima: 300 pages, 100 MB and one million words | One fact fits one image / distinct steps or trade-offs |
| LinkedIn native video | 20–60 seconds | 90 seconds, soft trigger; 3-second desktop or 2-second mobile minimum, 15-minute maximum; see LinkedIn media in the evidence reference for file limits | One visible action / a demonstrated sequence, captioned |
| X post | 80–240 weighted characters | 280 weighted characters, platform limit for ordinary posts | One proposition / link an artifact instead of forcing a thread |
| Bluesky post | 80–260 graphemes | 300 graphemes and 3,000 bytes, platform limit | One observation / only self-contained context |
| Mastodon post | 80–350 characters | 500 characters by default; check the instance | One observation / only self-contained context |
| Social thread | Each installment stands alone | No numeric ceiling; if it needs numbering to make sense, write an article | Rarely longer; see Split vehicles |
| Community answer (Reddit, GitHub Discussions, forums) | The direct answer, plus only the context or code the question needs | No numeric ceiling; follow the community's rules | You've answered already and can link / the asker needs a reproducible answer |
| Hacker News | Not drafted by AI; see Channel notes | None set here | None set here |
| Maintained documentation | No pilot word band; keep the answer complete and findable | Split by reader job, not word count; see `cratis-documentation-writing` | A lookup or distinction / a reference that needs scope and exceptions |
| Blog article | Quick answer 500–900 words; argued essay 1,200–2,200 | 3,000 words, soft split and navigation trigger | One answer / evidence, method, examples, alternatives |
| Technical tutorial | 1,000–2,500 words, end to end | 3,500 words, soft split trigger; never cut a required step | A bounded how-to / setup, result, failure check, cleanup, version caveats |
| Newsletter | 150–350 words for one update; 350–600 for a digest | 600 words, soft trigger to link out or split | One takeaway / distinct items readers asked for |
| YouTube Short | 20–60 seconds | Square or vertical and at most 3 minutes; YouTube blocks Shorts over 60 seconds with an active Content ID claim | One visible behavior / only if the result needs it |
| Long video or demo page | 5–15 minutes | 30 minutes, soft trigger for chapters or a split; training can run longer | One operation / architecture, setup and observed outcome |
| Release note and announcement | One or two sentences per change; announcement 250–600 words | No hard ceiling; split by job | Routine fixes / breaking behavior, affected versions, action, rollback limits |

What supports each row, and how weak it is, is in the Evidence by format section of the
length evidence reference.

### Reasons to go shorter

- The piece makes a single distinction, such as the difference between two commands, and one
  example shows it.
- A maintained source already holds the depth. Give one useful finding in the piece, then link
  the documentation page or runnable sample for the full procedure or evidence.
- The audience is cold. People who don't know the product won't read five paragraphs to learn
  whether it concerns them.
- The second half says the first half again, or the ending restates the opening as a lesson.

### Reasons that earn more length

- A worked example the reader can follow from input to observed result.
- A method. When you report a result, say how you got it, what you compared and what you
  didn't control. A performance result is long because the experiments make the number
  believable: what was measured, the experiments run, what each cost and the result's scope.
  Take them out and the number has nothing behind it.
- A counterargument or simpler alternative, with enough room to be fair to it.
- A procedure that breaks if you cut a step: setup, the run, how to tell it worked, what to
  do when it didn't, and cleanup.

### Channel notes

- **LinkedIn posts.** The personal-profile length figures and the fold estimates are vendor
  observations: not causal, and the fold depends on the device. Personal-profile engagement
  does not establish an optimum for company pages. Put a complete proposition before the fold
  and check the composer rather than relying on one character count. The opening itself
  belongs to `cratis-social-feed-post`.
- **LinkedIn media.** Posts lead with media by default, and a text-only post is a deliberate
  choice recorded with the post. That is the Cratis editorial default and an open hypothesis
  being measured, not a proven effect. For length, the text and the asset divide the work:
  decide what the asset carries, write the text for what it doesn't, and count a document's
  pages as part of its length. Media and branding rules belong to `cratis-social-feed-post`.
- **Release notes.** Use the band only to notice when a release note, migration guide or
  announcement is trying to do another's job; the split itself belongs to
  `cratis-release-notes`.
- **Hacker News.** No length is set because AI doesn't write or edit anything Cratis posts
  there: titles, text or comments. HN's guidelines say not to post generated or AI-edited
  text in comments and not to put generated text in posts. Cratis's broader rule, that a
  person writes every title, submission and comment, is its own human-authorship policy. An
  agent may gather facts and links for that person to check.

### Split vehicles

Split where the reader's jobs divide. The midpoint of the word count is almost never one of
those places.

- **Canonical piece with native entry points (default).** The full article, tutorial or
  sample lives in one maintained place with versions and limits. Each channel gets an entry
  point written for it that is useful without the click: one finding, one image or document,
  and the link. Most long work should go this way.
- **Document post.** Choose it when the material is a sequence of distinct steps or
  trade-offs, one per page. Past about 12 pages, review whether it reads better as two
  documents or an article; keep it together when the reader's task justifies it.
- **Series.** Choose it when the parts are separate jobs a reader might want on different
  days, such as setup, then modeling, then operations. Each part names its job, works alone
  and links to the others. No cliffhanger endings.
- **Thread.** Only when every installment is worth reading alone. A thread that exists because
  the copy didn't fit in one post is an article split into pieces nobody can find again.

### Cut order

Cut in this order: the preamble, restatements and closing summaries, a second example that
shows the same thing, background this reader already has, and optional depth that can move to
the linked source.

Never cut the required steps, the version and environment, a material limit, a hedge that
changes what the reader does, or the source of a number. After cutting, check that each
identifier, number and limiting word from the longer draft survived, using the check in
`cratis-writing-voice-and-cadence`. If the piece still won't fit a platform limit, the
vehicle is wrong.

### Batch variety

Look at the last 10–20 pieces on one channel together. Write down each one's length in the
channel's unit and sort the list. When nearly all of them land in the same narrow band, the
batch reads as a template before anyone gets to the subject.

Fix the spread by subject, never by picking lengths at random: run the Default path again for
each queued piece. Some subjects are a single distinction and should be short; some come with
a worked example and should run long. A post padded to be this week's long one is worse than
the template it replaces.

Pilot mix targets for a LinkedIn account:

- In any 10 consecutive posts, at least two short one-idea posts under about 600 characters.
- In the same 10, at least two longer worked-example or method posts over about 1,500
  characters.
- The rest in between, with no more than about half of the 10 inside any single 400-character
  window.
- For media-led posts, page counts vary too. Not every document has eight pages.

These are editorial targets to measure against, not optima. No study says two short posts in
ten does anything for an account. Revise them once you have a few months of your own results.

The same idea applies elsewhere: mix quick how-tos with end-to-end tutorials, quick answers
with argued essays, and single-update newsletters with digests. If the queue can't meet the
mix because every planned subject has the same shape, the subject list is the problem; take
that to whoever owns the editorial plan rather than padding or trimming to hit the numbers.

### Measure whether the length worked

- **Signals that count:** substantive comments (a question about the mechanism, a
  counterexample, someone saying they tried it), visits to the linked page or sample through
  tagged links, and task completion where the product already measures it lawfully.
- **Signals that don't:** engagement rate says little about length. Document engagement can
  include the clicks that advance pages, and a click to the next page says nothing about
  whether the reader understood it.
- **Comparisons:** compare within one account and across similar subjects, and report raw
  counts with their denominators beside any rate. Ten or twenty posts is a small sample;
  subject and timing can confound the comparison. Treat a result that changes with one
  additional post as inconclusive.
- **Before a pilot:** write the question and what would answer it.
- **Before changing practice:** a small difference between observed engagement rates is not
  proof that a length caused it. Report the absolute difference, the audience and the
  denominator first.

## Stop conditions

- Stop and ask the owner when the reader's job can't be named in a sentence.
- When the job can't meet a hard acceptance rule without losing a required step or a material
  limit, split or change the vehicle. If the owner insists on the original vehicle, report the
  conflict.
- Require sources for empirical claims and platform limits; label unsourced editorial targets
  as hypotheses.
- Stop at Hacker News. A person writes anything posted there.
- Planning or reviewing length never authorizes publishing, scheduling, uploading or
  replying. An agent does none of these.

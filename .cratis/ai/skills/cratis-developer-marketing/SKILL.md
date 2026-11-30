---
name: cratis-developer-marketing
description: Use when planning how developer content reaches its readers, such as a launch, channel and account choice, repurposing, community participation, cadence or adoption measurement. Not for drafting or reviewing a short social post (use cratis-social-feed-post).
license: MIT
---

# Developer marketing

## Contents

- What a plan is
- When to use another skill
- How developers find and judge a tool
- Default path
- Capability catalog
- Stop conditions
- Folklore

## What a plan is

A distribution plan is the work around a piece of content: who it is for, where the full
version lives, which channels get a native version of it, who answers the replies, and how
anyone will know whether it helped. It does not write the post, the article or the sample.

This is a non-SDK workflow; no language reference is needed.

Nothing in a plan is published, scheduled or replied to by an agent. A person does all
three, because each is a public statement in someone's name and venues increasingly reject
automated posting. A plan authorizes nobody to publish, schedule, reply, tag or upload.

A plan works from the top down:

1. **Pillar:** a recurring question the audience actually has.
2. **Canonical source:** one owned, versioned article, tutorial or documentation page for
   each piece of the pillar, holding the full explanation, the runnable path and the limits.
3. **Derivatives:** channel-native pieces, each a complete, smaller insight. Not a teaser,
   and not the same text pasted everywhere.
4. **Community answers:** replies to questions people are already asking, linking the
   canonical source only when it answers them.
5. **Measurement:** a stated expectation, checked against a progression of stages that are
   never added together.

Repurposing takes the core idea into a new format. Crossposting copies the same text. Plan
the first; the one copy worth making is a whole article syndicated with its canonical URL
pointing at the source (see Repurposing in the catalog). A derivative stays useful to
someone who never clicks, and links the canonical source when the reader needs it, such as
the runnable sample the post is about.

Read [how to judge marketing claims](references/playbook-evidence.md) when a plan depends
on a channel rule, a survey result, a company practice or a growth claim. Read
[measurement](references/measurement.md) when choosing metrics, tagging links, preparing a
scorecard or designing a small-sample experiment.

## When to use another skill

- Drafting, adapting or reviewing a short feed post or its media: `cratis-social-feed-post`.
- A piece's length or where to split it: `cratis-content-length`.
- Voice, stock phrasing, attributed writing or sameness across a batch:
  `cratis-writing-voice-and-cadence`.
- Release facts, migration guidance or the announcement text: `cratis-release-notes`.
- Runnable examples, tutorials or command and output pairs: `cratis-technical-examples`.
- Search metadata, structured data and indexing of the canonical page:
  `cratis-discoverability`.
- Writing the canonical documentation page itself: `cratis-engineering-docs-authoring`.

## How developers find and judge a tool

Readers arrive through documentation, self-serve trials, search, peers and, increasingly,
AI assistants, whose referrals analytics undercount. Developer surveys point the same way,
though each answers a different question and all are stated preferences of self-selected
respondents, not measured purchases, so never splice them into one funnel:

- documentation is the resource respondents learn from most;
- starting a free trial and asking developers they know are how most research a tool to buy;
- APIs and a reputation for quality attract; security or privacy concerns, then price, then
  a better alternative make them reject a tool;
- AI integration ranks near the bottom of what attracts, and more respondents distrust the
  accuracy of AI output than trust it.

The person who writes the code is often not the only one deciding. Executives and
engineering managers report the most influence over purchases. Plan two views of the same
capability: the implementer gets runnable evidence; the person accountable for the decision
gets an honest account of operational risk, migration, security scope, cost and support.
Don't build separate funnels for them. On a small team, one person may need both in a week.

Developers have seen every adjective. What moves them is a command, a measured number with
its method, a trade-off stated plainly, and a comparison a user of the other tool would
accept as fair. A post that can only say "it's powerful" gives the reader nothing to try or
forward to a colleague.

Platforms decide reach from what members do. LinkedIn's feed, for one, learns from what
members read, like, comment on, return to or scroll past, and publishes no weights and no
early-engagement cutoff. A platform rule says what is permitted or counted, not what works,
so recheck the live rules before planning around one.

## Default path

1. **Name the reader, their task and the pillar question.** Done when each is one sentence
   that a reader in that role would recognize.
2. **List every product claim the pieces will make** and get each verified against the
   released product before anything is drafted. Done when every claim has a verified source
   or is cut.
3. **Fix the canonical source:** its URL or planned page, the product version it documents,
   and the owner who keeps it current. Done when the runnable path and the limits live
   there, not in a derivative.
4. **Choose a few derivatives**, each with channel, account, author, format and the one
   insight it carries, and hand the drafting to the owning skill. Done when every row is
   complete and the author of each first-person piece has confirmed the experience. Names
   in this example are illustrative: *LinkedIn · founder account · founder writes ·
   two-image post · why the team rebuilds a read model from events instead of migrating a
   table*.
5. **Pick community venues.** Done when each venue has its current rules checked and names
   the person who will answer there.
6. **Count capacity in hours:** claim verification, assets and alt text, replies on launch
   day and the week after, and maintaining the canonical page and any syndicated full
   copies. Done when the cadence fits those hours and each full copy has an owner.
7. **Write the measurement hypothesis:** one primary outcome, the smallest difference that
   would change a decision, the observation window and the stop rule. Done when every
   metric names its event and denominator and has a scorecard row.
8. **Hand the plan to a person.** Done when the plan names who publishes, schedules and
   answers.

## Capability catalog

### What a first encounter offers

- **The interface, with real identifiers at a stated product version:** every piece that
  shows the product; it is what a developer would call.
- **Failure behavior:** whenever a piece shows the happy path, show what happens when things
  go wrong.
- **Limits, in the sentence they limit:** always, including the cases the tool doesn't
  handle.
- **A path the reader can run in minutes, with a visible result:** on the canonical source;
  derivatives link to it.
- **A number with its method and scope:** only for something measured. "P99 lookup latency
  for this path" is a claim; "faster" is decoration.
- **A fair comparison:** against the alternative a reader would actually consider, including
  "keep doing what you do now", and only once you can state that alternative's strengths.
- **Extra proof for AI features:** any claim about AI behavior, given how many developers
  distrust AI output.
- **Never:** manufactured urgency ("before it's too late"), fake consensus ("everyone is
  moving to..."), unattributed authority ("studies show").

### Openings and story shapes

- **Opening:** a specific, truthful proposition about the subject that the piece then
  delivers; it names the problem or the result and never withholds the subject to force a
  click. Headline experiments on one news site found that wording changes clicks, that
  concreteness helped vague headlines and hurt already-concrete ones, and that negative
  words raised clicks slightly; none measured trust, reading or adoption by engineers, and a
  click says nothing about whether the reader felt misled.
- **Incident or bug:** the symptom, the first assumption, how the cause was found, the fix,
  and what still isn't solved; when a real incident exists and the named author owns it.
- **Before and after:** the code or model a reader writes today, the changed version, and
  what it costs; when the change is in what the reader writes.
- **Teardown with its method:** what was measured, how, on what, and where the method is
  weak; when there are measurements.
- **Decision with its trade-offs:** the options considered, why they were rejected, and what
  was given up; when explaining a design choice.
- **Real or labeled:** incident and "I was wrong" stories must be real and owned by the named
  author. Never invent a failure, a customer, a late night or a change of mind; say so in
  the text when a scenario is illustrative.

### Repurposing

- **One idea per derivative:** a single finding, mechanism, trade-off or measured number
  from the canonical piece, complete on its own; always.
- **Format from the idea:** behavior over time or a UI as a short recording, a mechanism as a
  diagram or image card, a decision as text with its trade-off; the asset itself is chosen
  in `cratis-social-feed-post`.
- **Syndicated copy:** use a full copy only when readers there read in full, an owner can
  maintain it, and the platform's canonical URL can be confirmed. Set it to the owned
  source; it signals a preference to search engines, not a guarantee of search credit.
  If you can't confirm the setting or maintain the copy, use a native derivative instead.
- **Answer from an explanation:** the reasoning rewritten for the asker's context, not
  pasted; when the same question recurs in a community.
- **Product change:** fix the source first. Update or visibly retire outdated full copies
  with a notice at the top and a link to the current path; remove copies you can't correct
  or label. Readers may land there directly. Don't re-share stale derivatives.

### Channels

Length and character limits are in `cratis-content-length`; feed drafting and media are in
`cratis-social-feed-post`.

| Channel | Use it for | Norms to respect |
| --- | --- | --- |
| LinkedIn | One insight for practitioners and decision-makers | Posts lead with media by default; text-only is a deliberate, recorded choice |
| X, Bluesky | A single finding inside an ongoing conversation | Short, conversational, one idea per post |
| Mastodon | Technical peers who expect context in the post | Each server has its own rules; alt text on every image |
| Reddit | Answering a question a community asked | Read that subreddit's current rules first; say you work on the project |
| Hacker News | Original technical work people can try or learn from | Human-written Cratis copy; submit the original source, usually with its original title; don't use HN mainly for promotion or solicit votes, comments or submissions |
| DEV (dev.to), Hashnode | A maintained, tested full copy for readers there | Follow Syndicated copy above. On DEV, set `canonical_url` and disclose AI use truthfully with `ai_disclosure_level`; on Hashnode, confirm the current cross-post controls before planning a copy |
| GitHub repository | Developers who arrive at the code first: what it is, the shortest runnable path, links to the documentation | README current with the latest release; its search identity is in `cratis-discoverability` |
| Talks and meetups | One problem worked through for a room, recorded where the organizer allows | The organizer's rules on product mentions; a problem, not a pitch; slides link the canonical source |
| YouTube | Behavior that needs to be seen: debugging, a sequence, a UI | Title and thumbnail match what the video shows |
| Newsletter | Repeat contact with people who asked for it | One or a few things subscribers want; judge by replies and clicks, not opens |
| Search and answer engines | People who arrive with a task | Descriptive titles, accurate current pages; AI referrals are undercounted |

- **LinkedIn media default:** leading with an explanatory asset is the Cratis editorial
  default and an open hypothesis the team is measuring, not a proven cause of reach. Record
  the reason when a post goes out as text only, so the comparison stays honest.
- **Cratis mark:** every published Cratis media asset carries it, as a brand and attribution
  rule rather than a growth claim; budget asset time for it. `cratis-social-feed-post` owns
  placement and framing.
- **Hacker News titles:** use the original title unless misleading or clickbait; remove the
  site name, trim gratuitous numbers and don't editorialize.
- **Hacker News authorship:** HN prohibits generated text in submissions, automated posting,
  and generated or AI-edited comments. Cratis is stricter: a person writes and edits all
  Cratis copy, including titles. The assistant only gathers facts and links.

### Accounts

- **Founder account:** firsthand judgment, such as what they decided, what surprised them and
  what they would do differently; written or approved by the founder, in their words.
- **Company account:** reviewed product facts and maintained explanations, as the team that
  built them.
- **Employees:** share or comment when they have something to add from their own work, such
  as a sentence about how they used the feature.
- **Measure each account against its own history.** One company reports that individuals'
  LinkedIn content does better than brand content, with no effect size; don't assume a
  founder multiplier.
- **Off limits:** engagement pods, coordinated likes, scheduled "thanks for sharing"
  comments, requests for votes, and putting an opinion or experience in someone's mouth.

### Community participation

- Answer the question that was asked, in full, in the thread. Link only when the link adds
  something the answer can't hold.
- Say you work on the project whenever you mention it.
- Read and follow the venue's current rules. Being able to join a server does not grant
  permission to promote in it.
- Don't drop the same link into several communities on launch day.
- In specialist groups that run on member-proposed problems, bring a problem to work
  through, not a pitch.
- A project-adjacent venue such as GitHub Discussions needs someone who answers and marks
  questions resolved. Don't open a new chat community until someone can
  moderate it.

### Launches

- **Release versus launch:** the product team ships when a change is ready and documented;
  the launch is a later, deliberate effort to explain it to people who haven't heard of it.
- **Launch plan:** the canonical piece, the few derivatives, who is present to answer on
  launch day and the week after, and what would count as a good result.
- **Launch week:** a run of separate daily announcements, as some developer-tools companies
  hold; plan one only when engineering can have an item ready for each day.
- **Author:** the person who built the feature is often the right one to write the technical
  piece and pick its channels.

### Cadence

- **Whole cost:** verifying product claims, making and checking assets, alt text, answering
  replies, and updating the canonical page when the product changes. Set a pace that covers
  all of it.
- **No required frequency.** One large vendor study associates two to five LinkedIn posts a
  week with more impressions per post than one, and it is observational; one developer-tools
  company sets no volume goals at all. Start with what the team can sustain, keep it steady
  long enough to compare against itself, and change one thing at a time. A burst followed by
  weeks of silence is hard to measure and leaves replies unanswered.
- **Replies are part of the work.** Vendor data associates author replies with higher
  engagement within an account and does not claim cause. Plan the time anyway: a technical
  question left unanswered under a post is a reader who got stuck.

### Measurement

The stages, metric definitions, tagging convention, scorecard and experiment design are in
[measurement](references/measurement.md).

- **Stages, each in its own column:** production and effort, relevant attention, qualified
  arrival, evaluation intent, adoption and learning. Never add them up as if they counted
  the same people.
- **Separate rows:** founder and company accounts; paid and organic.
- **Read the real event:** a star is a bookmark and an impression is a render. In GA4,
  report session-scoped arrivals separately from event-scoped key-event credit. Direct
  can mean missing attribution; paid and organic last click credits the last eligible
  channel and excludes Direct unless the path is entirely Direct. Report the event,
  scope, model where relevant, and denominator, not what supposedly persuaded a reader.
- **Self-reported attribution:** an optional free-text "How did you hear about us?" where
  people already stop; report how many answered beside every figure.
- **Tagged links:** on links you control; skip them in community answers where the venue
  frowns on tracking links.
- **Scorecard:** one row per piece per observation window; "not measured" instead of a guess.
- **Two clocks:** review a piece after several days, then the canonical page's arrivals
  again a few weeks later; social is fast and spiky, search slow and compounding.
- **Small-sample experiment:** when comparing formats or accounts on a small team; the
  result is a local observational pilot unless there was a real holdout, never a promised
  growth effect.

## Stop conditions

Stop and ask when:

- the author of a first-person piece hasn't confirmed the experience;
- a claim has no verified source;
- a venue's current rules are unknown;
- the plan depends on tracking the site doesn't already have with consent.

## Folklore

| Claim | Status |
| --- | --- |
| A link in the LinkedIn body kills reach, so always put it in the first comment | Unproved; format studies don't isolate link placement |
| The first hour decides a post's fate | No disclosed cutoff |
| Use exactly N hashtags, or saves outrank likes | No published weights or counts |
| Carousels reach more developers and drive adoption | Observed engagement can include slide clicks; adoption not measured |
| Founder posts get a fixed reach multiplier | One company's observation, no effect size |
| Everyone should post two to five times a week | Observational association, not a prescription |
| Negative or mystery hooks win with engineers | Past news-site clicks only; not trust or adoption |
| Documentation only matters after the sale | Developers report using docs to learn and onboard |
| Stars, impressions, followers or last clicks equal adoption | Different events; report the real one |
| Hacker News is a channel for polished promotional replies | Its rules prohibit generated text and primarily promotional use |

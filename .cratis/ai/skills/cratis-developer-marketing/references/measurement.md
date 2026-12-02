# Measurement

## Contents

- The stages
- What common metrics mean
- Self-reported attribution
- A UTM convention
- Scorecard template
- Small-sample experiments
- Sources

## The stages

| Stage | What to record | What it tells you | What it doesn't |
| --- | --- | --- | --- |
| Production and effort | Pieces shipped by account and type; author, reviewer and asset hours; date the product facts were last checked | What the program costs and whether its claims are fresh | Anything about the audience |
| Relevant attention | Native impressions and reach per post; substantive technical comments and questions, counted and categorized by hand; author replies | Platform-reported exposure and observed discussion; audience relevance requires separate evidence | Whether the people reached were the intended audience, went anywhere, or learned anything |
| Qualified arrival | Tagged visits to the exact canonical page; engaged sessions or a next-page action; search queries and clicks for that page | That a visit arrived through a tagged link or a search result | Every influence before that visit |
| Evaluation intent | Visits to prerequisites, examples, migration or limits pages; copy, run or download events if already instrumented with consent; distinct useful questions in the project's discussion venue | Signals consistent with product inspection, not proof of intent | Whether the visitor intended to evaluate the product, installed it, or succeeded |
| Adoption and learning | First successful task and return use, only where the product already measures them lawfully; recurring questions; optional self-reported source | The strongest signal available, and often missing | Why it happened, on its own |

Keep founder and company accounts in separate rows. Keep paid and organic separate. Don't
add the columns up into "people reached" or "attributed users". They count different events,
often of the same person.

## What common metrics mean

| Metric | What it is | Don't read it as |
| --- | --- | --- |
| Impressions | Times the platform showed the post | People who read it |
| Engagement rate | Interactions divided by the report's stated denominator. Record included interactions and whether the denominator is impressions, reach, followers, or another measure; compare only compatible definitions. At least one published carousel analysis counts slide-advance clicks as engagement | Comprehension, trust, or interest in the product |
| Comments | Replies of any quality | Qualified interest, until you read and categorize them |
| Followers, subscribers | Accounts that opted in at some point | Active readers or users |
| GitHub stars | GitHub describes starring as a way to find a repository again later | Installation or use |
| Registrations for an event | People who signed up | Attendance, or demand beyond that event |
| UTM-tagged visit | An arrival through a link carrying source, medium and campaign tags | Everything that influenced the visitor before that click |
| GA4 session acquisition | In Traffic acquisition, `Session default channel group` describes where new sessions came from, using paid and organic last click at session scope | Credit for the key event across the user's path |
| GA4 first-user acquisition | In User acquisition, `First user default channel group` describes where users were first acquired | Where a returning session came from |
| GA4 key-event attribution | Event-scoped channel dimensions assign credit to touchpoints leading to a named key event, using the model for that report | A count of arrivals, or proof of what persuaded someone |
| Direct traffic | GA4 reports `(direct) / (none)` when there's no clear source. That includes typed URLs and bookmarks, but also visits with missing source or referral information | Proof of a typed URL, a bookmark, or the absence of earlier influence |
| Search Console data | Google Search impressions and clicks by query, page and country | Task success on the page |
| AI assistant referrals | Visits whose referrer identifies an AI tool. One vendor sample of 3,000 sites put them at 0.17% of the average site's traffic (Audience and adoption surveys in [the evidence ledger](playbook-evidence.md)); some visits arrive as Direct | A complete count of AI-driven discovery |

Under paid and organic last click, the last eligible channel gets all the key-event credit
(a click-through or a qualifying YouTube engaged view). Direct is ignored unless the whole
path is Direct. For example, a path of Email → Direct ending in a signup credits Email; a
Direct-only path credits Direct. Name the report, scope, key event and model when reporting
that credit. Report session arrivals separately, and give the denominator for rates.

## Self-reported attribution

Ask "How did you hear about us?" as an optional free-text question at a point where people
already stop, such as signup, a contact form or a support request. It catches influence that
never produced a click: a colleague's recommendation, a talk, an answer from an AI tool.

Treat it as triangulation. Answers depend on memory and on who bothers to answer, and many
people won't. Report the number who answered next to every
figure, and compare its story with the tagged and native data. Where all three point the
same way, you have something. Where they disagree, say so.

## A UTM convention

Tag links you control, and keep the scheme boring enough that nobody improvises:

```text
utm_source=linkedin       # the site the link lives on
utm_medium=social         # social, email, community, video
utm_campaign=<pillar>     # the recurring question, not the date
utm_content=<piece-id>    # which derivative carried the link
```

Don't tag links inside community answers when the venue's norms frown on tracking links. An
untagged honest answer is worth more than the attribution.

## Scorecard template

Fill one row per piece per observation window. Leave a cell marked "not measured" instead of
guessing. Keep raw exports, identifiers and personal data out of content repositories.

| Field | Example entry |
| --- | --- |
| Piece | URL or post ID, account, author |
| Type and topic | LinkedIn document post, pillar name |
| Canonical source | Page URL and product version |
| Published | Date, organic or paid |
| Window | Days observed, and date reviewed |
| Effort | Author, review and asset hours |
| Attention | Impressions; substantive comments and questions (count, with categories) |
| Replies | Author replies, and questions left open |
| Arrival | Traffic acquisition, session-scoped: tagged sessions to the canonical page; engaged or next-page sessions |
| Evaluation | Visits to examples, limits or migration pages; useful questions in the discussion venue |
| Key-event credit, if reported | Key-event name and credited count by channel; report and attribution model, separate from sessions |
| Adoption | First-task or return-use events if measured; otherwise "not measured" |
| Self-reported | Mentions of this piece or channel, with how many people answered |
| Notes | Anything that confounds the week: a release, an outage, a holiday |

Review a piece after several days, then look at the canonical page's arrivals and evaluation
signals again a few weeks later. One developer-tools company describes social discovery as
fast and spiky and search as slow and compounding, so judge each on its own clock.

## Small-sample experiments

A small team won't get statistical certainty from its own posts. It can still run a fair
comparison and avoid fooling itself.

1. Write the question before publishing. For example: "On the company page, do posts that
   show one mechanism in a two-card image bring more qualified arrivals and implementation
   questions than matched text explanations?"
2. Hold the account constant and match topics and claim readiness as closely as you can.
   Alternate the formats so one doesn't get all the good weeks.
3. Name one primary outcome and the smallest difference that would change what you do.
   Impressions alone are not a primary outcome.
4. Fix the observation window for every post in advance.
5. Write the stop rule: how many posts per arm, or how many weeks, before you decide, and
   what result counts as inconclusive. Also note any harm that stops it early, such as a
   drop in substantive replies or a format eating into reply time.
6. Record production time for each arm. A format that performs slightly better at triple the
   effort may not be the better choice.
7. Report raw counts per arm and the spread between posts, not only an average. Say plainly
   when the result is inconclusive, which will be often.

One post doing well is not a finding. One developer-tools company's handbook makes the same
point about a single successful video. A large scheduling vendor suggests starting at a
sustainable frequency and trying a higher one for a month while tracking the change (Distribution, frequency and replies in [the evidence ledger](playbook-evidence.md)); that is an observed association, not a target. Treat
that as a pilot you run and measure, not a result you can borrow.

Call the result a local observational pilot unless you had a real holdout, and never promise
a causal growth effect from it.

## Sources

Official definitions. Recheck the live page before relying on a definition.

- [Google Analytics, campaign URL parameters](https://support.google.com/analytics/answer/10917952)
- [Google Analytics, default channel groups](https://support.google.com/analytics/answer/9756891) and [traffic-source dimension scopes](https://support.google.com/analytics/answer/11080067)
- [Google Analytics, Direct traffic](https://support.google.com/analytics/answer/15258820)
- [Google Analytics, attribution models](https://support.google.com/analytics/answer/10596866)
- [Google Search Console overview](https://developers.google.com/search/docs/monitor-debug/search-console-start)
- [GitHub Docs, saving repositories with stars](https://docs.github.com/en/get-started/exploring-projects-on-github/saving-repositories-with-stars): stars are a bookmark, not adoption
- [GitHub Docs, about Discussions](https://docs.github.com/en/discussions/collaborating-with-your-community-using-discussions/about-discussions)
- [LinkedIn Help, Page analytics](https://www.linkedin.com/help/linkedin/answer/a547077)

Vendor observations used for planning (Ahrefs referral share, Buffer cadence and replies) are in
[the evidence ledger](playbook-evidence.md); they are associations
in the vendors' samples.

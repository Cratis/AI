# Judge a marketing claim before using it

## Contents

- Match the claim to the evidence
- Check before repeating common claims
- Evidence ledger
- Specialist audience examples
- Coverage gaps

## Match the claim to the evidence

- **Platform rule:** check the platform's current documentation or composer.
  A rule describes what is permitted or counted, not what will work. Check
  community rules before proposing a post, answer, or follow-up.
- **Survey:** use responses to frame hypotheses about a specific audience.
  Check who was recruited, which question was asked, and its denominator.
  Don't turn stated preferences into observed purchases, compare answers to
  different questions as a trend, or treat every role as the decision-maker.
- **Observational benchmark:** check whose accounts and posts were measured,
  what counted as engagement, and what else changed. Don't turn a correlation
  into a publishing frequency, formula, or guaranteed outcome.
- **Company practice or case example:** extract the technique and its cost,
  not a predicted result. Make a small, measurable pilot for the intended
  audience. A specialist's success is not evidence for a general audience.

## Check before repeating common claims

- Opening variants can affect clicks without helping the reader evaluate a
  tool. Don't borrow a headline tactic from news or infer trust from clicks.
- A link-format comparison does not isolate link placement. Don't move a link
  out of the body without a reason relevant to the reader or a local test.
- Don't invent first-hour cutoffs, ranking weights, hashtag counts, or a
  founder-reach multiplier. For each derivative, tie format and timing to
  the useful action a reader can take.
- A carousel page advance, author reply, or native impression is not adoption.
  Check definitions and measure the behavior of interest separately.

## Evidence ledger

### Audience and adoption surveys

These come from different questions in different years and do not describe one funnel. Do not
splice them into a purchase funnel, and do not read them as measured behaviour.

| Question and year | Sample | Result | Limit | Source |
| --- | --- | --- | --- | --- |
| Resources used to learn in the past year, 2025 | 46,708 responses | Technical documentation 67.8%, the most-used resource | Recruited mainly through Stack Overflow's channels | [Stack Overflow 2025](https://survey.stackoverflow.co/2025/developers/) |
| How they discover and research a tool to buy, 2024 | Work survey | Start a free trial 75.2%; ask developers they know about 72.5% | The page's narrative says "evaluate", but the question is about discovery and research | [Stack Overflow 2024 work](https://survey.stackoverflow.co/2024/work/) |
| Features that matter when endorsing a purchase, 2024 | 36,083 responses | APIs 75.2%, reputation for quality 71% | The question does not show that APIs make endorsement more likely, which is the page's wording | [Stack Overflow 2024 work](https://survey.stackoverflow.co/2024/work/) |
| Attraction and rejection factors for work projects, 2025 | Work survey | Attraction: APIs rank 1, quality 2, AI integration 9 (second to last). Rejection: security or privacy 1, prohibitive pricing 2, better alternatives 3 | Rank, not share; self-reported | [Stack Overflow 2025 work](https://survey.stackoverflow.co/2025/work/) |
| Influence over purchases by role, 2024; endorsements, 2025 | Work surveys | 2024: senior executives 99%, engineering managers 87%, product managers 77% report some influence. 2025: 48% endorsed or influenced a technology in the past year | An endorsement may lead to no purchase | [2024](https://survey.stackoverflow.co/2024/work/), [2025](https://survey.stackoverflow.co/2025/work/) |
| Where they first go with a technical question at work, 2024 | Professional developers | About 55% traditional search and 15% AI-powered search; the question is where they first go, not what they trust | A different question from the one above | [Stack Overflow 2024 professionals](https://survey.stackoverflow.co/2024/professional-developers/) |
| Trust in AI tool output, 2025 | AI survey | 46% distrust accuracy and 33% trust it; biggest frustrations: almost-right answers 66%, slower debugging of AI code 45% | Stated attitudes of respondents | [Stack Overflow 2025 AI](https://survey.stackoverflow.co/2025/ai/) |
| Onboarding resources, Q1 2025 | Developer Nation report | Documentation essential 39.3%; tutorials and how-to videos 32.7%; sample projects 28.9%. The most common first-use problem with vendor resources was a lack of examples suited to the reader's skill level (16.3%) | The public page does not give each item's denominator | [Developer Nation](https://www.developernation.net/developer-reports/dn29/) |
| AI chatbot referral share | Vendor sample of 3,000 sites, published 2025-02-06 | 0.17% of the average site's traffic came from AI chatbots; 63% of sites received some | Vendor sample, not whole web; some AI visits arrive as Direct; says nothing about buyer intent | [Ahrefs](https://ahrefs.com/blog/ai-traffic-study/) |

### Openings and clicks

All concern headline or image clicks on news sites. None measures engineer trust, depth of reading
or product adoption.

| Study | Design and population | Result | Limit | Source |
| --- | --- | --- | --- | --- |
| Upworthy Research Archive, peer-reviewed dataset (2021) | 32,487 randomized headline-and-image experiments, January 2013 to April 2015, one U.S. news and entertainment site | A data archive of randomized A/B tests | Whole packages varied, so single properties are not isolated | [Scientific Data](https://www.nature.com/articles/s41597-021-00934-7) |
| Headline concreteness, registered report (2025) | 8,977 one-image tests from the archive | More concreteness helped headlines that were too vague and hurt ones already too concrete | One site's mostly American readers | [Scientific Reports](https://www.nature.com/articles/s41598-024-81575-9) |
| Predicting the winning headline, registered report (2023) | Pairs of headline variants from the archive | Linguistic features predicted the higher-CTR variant 54% of the time | Barely above a coin flip | [PLOS ONE](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0281682) |
| Negativity, registered report (2023) | Archive experiments | Each additional negative word raised CTR by about 2.3% relative (not percentage points) for an average-length headline | The site's clickbait style limits generalizing | [Nature Human Behaviour](https://www.nature.com/articles/s41562-023-01538-4) |
| Clickbait and interactions, observational (2022) | More than 4,400 Facebook posts from 10 news sources | Clickbait features associated with interactions in both directions | No click-through data | [PLOS ONE](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0266743) |

Google's title-link guidance asks for descriptive, concise titles and warns against vague or
needlessly long ones. It governs search titles, not social hooks. Official:
[Google Search](https://developers.google.com/search/docs/appearance/title-link).

### Platform rules and sources

Platform rules say what is permitted or counted, not what works. Recheck the live page before
prescribing a tactic. The feed character and fold limits are in the
length evidence of `cratis-content-length`; metric definitions (UTM, GA4 channels, GitHub
stars) are in the Sources section of [measurement](measurement.md).

| Claim | Owner and source | Notes |
| --- | --- | --- |
| HN asks for the original source and usually the original title, with exceptions for misleading or clickbait titles, the site name, and gratuitous numbers. It forbids generated submission text, automated posting, generated or AI-edited comments, and soliciting votes, comments or submissions. Some self-posting is fine, but not primarily for promotion | Hacker News: [guidelines](https://news.ycombinator.com/newsguidelines.html) | A person writes and edits all Cratis copy there, including titles |
| LinkedIn: members may use AI to refine language, but posts and comments should carry their own voice and perspective; apparently AI-generated content that lacks a clear perspective is less likely to be widely distributed beyond a person's immediate network. LinkedIn also says it is cracking down on automation tools, generic content, and comments posted at scale with little or no human involvement, and on responses that only restate the post | LinkedIn: [Keeping conversations real](https://news.linkedin.com/2026/keeping-conversations-real-on-linkedin) | Reported enforcement and permitted refinement are different things; neither is a Cratis editorial policy. Not a ban on AI assistance |
| LinkedIn's feed uses LLM-based retrieval and sequential ranking that learns from what members read, like, comment on, return to or scroll past | LinkedIn Engineering: [next-generation feed](https://www.linkedin.com/blog/engineering/feed/engineering-the-next-generation-of-linkedins-feed) (2026-03-12) | Publishes no weights and no fixed early-engagement cutoff, so hashtag counts or first-hour rules have no source here |
| DEV (dev.to) front matter has `canonical_url`, the link to the canonical version of the content, and `ai_disclosure_level`, the AI-usage disclosure (`not_disclosed`, `no_ai`, `some_ai`, `fully_autonomous`) | DEV: [editor guide](https://dev.to/p/editor_guide) | Set the source URL and disclose actual AI use; neither field promises ranking credit |
| Google treats a declared canonical URL as a preference, not a rule | Google Search: [canonicalization](https://developers.google.com/search/docs/crawling-indexing/canonicalization) and [syndicated content](https://developers.google.com/search/docs/crawling-indexing/canonicalization-troubleshooting#syndicated-content) | If the copy must stay out of search results, require the syndication partner to block indexing; if that is not available, don't publish a full copy |

### Company practice

Self-reports; none gives a controlled result. Each borrowed technique has an organizational cost the
self-report does not show.

| Company | What it says | Cost to weigh | Cannot establish | Source |
| --- | --- | --- | --- | --- |
| PostHog | Content is its main marketing effort; no arbitrary volume goals; decide who a post is for and how it reaches them before drafting; social is fast and spiky, search slow and compounding; individuals' LinkedIn content does better than brand content (no numbers); one video doing well is not enough to change strategy; separates a product release from a marketing launch | A writing team that treats content as the main effort | Any multiplier for founder posts | [content](https://posthog.com/handbook/content), [blogs](https://posthog.com/handbook/content/blogs), [social](https://posthog.com/handbook/content/social-media), [announcements](https://posthog.com/handbook/marketing/product-announcements) |
| Supabase | Launch Weeks, a week of separate announcements; rarely holds features back; the engineer who built a feature often writes its technical content | A multi-day launch needs daily items and release readiness from engineering | Impact: the posts report little | [launch week](https://supabase.com/blog/launch-week), [how we launch](https://supabase.com/blog/supabase-how-we-launch) |
| Linear (2020) | Changelogs cover what a human finds interesting; mention internal work only when it changes performance or experience | Editing discipline per release | Reader outcomes | [Linear](https://linear.app/now/startups-write-changelogs) |
| Tailscale (2020) | A first-person engineer's post that still explains the real logging pipeline | An engineer's time and a tolerant voice | That playful voice suits other topics | [Tailscale](https://tailscale.com/blog/the-log-blog) |
| Fly.io (2025) | Introduced an open-sourced component through its account of a 2024 outage and the bug behind it | Willingness to publish a failure | Adoption of the component | [Fly.io](https://fly.io/blog/corrosion/) |
| Vercel (2026-09-10) | Explains a latency problem, the obvious fix's cost, the production experiments and a 91% cut in P99 metadata lookup latency; the number applies to that lookup, not the whole CDN | Engineering time to run and write up experiments | Reader adoption | [Vercel](https://vercel.com/blog/how-we-cut-cdn-metadata-lookup-latency-by-91-percent) |

### Distribution, frequency and replies

All Buffer rows are vendor observation: association, not cause. Do not turn an observed
frequency into a target.

| Question | Population | Result | Limit | Source |
| --- | --- | --- | --- | --- |
| Cadence | More than 2 million LinkedIn posts from 94,000+ accounts | Two to five posts a week: about 1,182 more impressions per post and 0.23 percentage points more engagement than one a week; suggests starting sustainably and trying a higher pace for a month while tracking | Observational; Buffer's own users | [Buffer](https://buffer.com/resources/how-often-to-post-on-linkedin/) |
| Replies | Within the same account, LinkedIn posts, March 2026 report | About 30% higher engagement where the creator replied | Buffer says causation is uncertain; within-account, unlike the cross-platform format medians. See the Sources section of [measurement](measurement.md) | [Buffer](https://buffer.com/resources/state-of-social-media-engagement-2026/) |
| Format | Over 52 million posts across ten platforms, published 2026-03-05 | LinkedIn medians: carousels 21.77%, video 7.35%, images 6.52%, link posts 3.81%, text 3.18% | Medians of Buffer's dataset; format, not length or link placement | [Buffer](https://buffer.com/resources/state-of-social-media-engagement-2026/) |
| Business pages | 2.45 million posts from 26,000 company pages | Native documents lead at 7.00% by impressions | Socialinsider's engagement definition and sample differ from Buffer's, so the two cannot be compared | [Socialinsider](https://www.socialinsider.io/social-media-benchmarks/linkedin) |
| Personal-profile length | 372,126 posts | Longer posts associate with higher engagement up to 2,500 characters, then decline | See the LinkedIn text evidence in `cratis-content-length` | [AuthoredUp](https://authoredup.com/blog/linkedin-character-limit) |
| Carousel clicks | One agency's 114 posts | Slide-advance clicks are counted as engagement | Small, one account | [The SEO Works](https://www.seoworks.co.uk/downloads/data-led-analysis-of-linkedin-video-vs-carousels/) |

Buffer also distinguishes crossposting (the same content on several platforms) from repurposing (a
core idea reworked into a different format): [Buffer](https://buffer.com/resources/repurposing-content-guide/).

## Specialist audience examples

The .NET and event-sourcing audience is several places with different norms: broad discovery
through videos, newsletters, blogs and conferences, and deeper modeling conversations in narrower
venues. Audience counters are not active readers, and none of this shows which format works for a
product. These are formats to inspect, not adoption data.

| Example | Technique to inspect | What it does not show | Source |
| --- | --- | --- | --- |
| Kurrent discussion forum | Product and Domain-Driven Design categories in one forum (official site) | That the forum drives adoption | [Kurrent forum](https://discuss.kurrent.io/) |
| Virtual DDD | Sessions built around problems members bring, solved or not, with discussion continuing on Discord (official site) | Permission to promote there | [Virtual DDD](https://virtualddd.com/) |
| NDC | Most earlier talks are linked from its YouTube archive (official site) | Attendance or reach of any talk | [NDC](https://ndcconferences.com/) |
| Marten | Describes itself as a PostgreSQL-backed .NET document database and event store and links tutorials and chat (official site) | Which page converts | [Marten](https://martendb.io/) |

## Coverage gaps

Evidence gaps are not negative findings. The surveys and studies above come from recruited or vendor-instrumented
samples, and the Upworthy studies from one U.S. site. This ledger holds no evidence for particular
language ecosystems, countries, accessibility needs, socioeconomic groups or other populations, so
absence of data there does not mean a tactic fails. A vendor's customers or one site's readers are not a whole platform, and a
deck's click counts can inflate engagement. Before transferring a result to a different language,
geography or accessibility context, collect local evidence.

Treat developer surveys as stated preferences of self-selected respondents, not measured conversion or representative market share.

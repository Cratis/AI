# Check feed limits and claims

## Contents

- Check the preview and the rules
- Planning estimates for the preview
- Test claims before repeating them
- Evidence ledger
- Check accessibility
- Folklore

## Check the preview and the rules

Check the draft on mobile and desktop. The amount readers see before expanding
it depends on the interface; write a complete opening thought rather than
relying on a character estimate. When adapting a post, confirm the destination's
current limits before handing it over:

- Bluesky: 300 graphemes and 3,000 UTF-8 bytes (its `app.bsky.feed.post` record
  schema). Check both for text with emoji or combining characters.
- Mastodon: the default is 500 characters; check the destination instance. Every
  link counts as 23 characters, and a mention counts only its username part.
- X: an ordinary post allows 280 weighted characters; use the actual composer
  because URLs, emoji and some Unicode ranges are counted differently.

For Reddit, read the destination subreddit's rules before drafting; if they
aren't accessible, ask the author for them. [Reddit documents native Markdown for text posts](https://developers.reddit.com/docs/api/redditapi/models/type-aliases/PostTextOptions).
Preview the formatting in the destination composer rather than assuming that it
renders like another channel.

For Hacker News, provide the author with facts and original source links only,
not copy or edits. The author uses the original source and ordinarily its
original title, does not use the site primarily for promotion, and does not
solicit votes or comments. The guidelines prohibit generated text and automated
posting for submissions, and generated or AI-edited text for comments. Cratis's
human-only policy covers all its Hacker News copy, including titles. For Show
HN, check that readers can actually try the work, not just read about it.

## Planning estimates for the preview

Keep three kinds of number apart: hard limits (above), unofficial estimates and
interface behavior that varies.

- LinkedIn publishes a 3,000-character limit for a post ([LinkedIn Help](https://www.linkedin.com/help/linkedin/answer/a528176))
  and does not say whether a Page post differs, so check the Page composer
  for a team account. How much shows before "see more" is not published. A common heuristic is the first three lines on
  desktop. A third-party guide (AuthoredUp) estimates
  about 210 characters on desktop and about 140 on mobile. Treat these as
  planning figures: the fold depends on browser, device, font and line breaks, so
  confirm in the composer's preview and budget the conservative mobile figure.
- Bluesky and ordinary X posts show whole in the feed, so the whole post is the
  budget; X accounts with longer-post features can fold, so check the composer.
- The opening earns the reader's click. That expanding a post is a ranking
  signal is not established, so do not plan around it.
- LinkedIn's engineering description of its feed says a member's long dwells,
  likes, comments and shares feed ranking, that new posts get embeddings in
  near-real time, and that embeddings of posts gaining engagement are refreshed,
  with the pipeline fresh within minutes. It names no fixed engagement window or
  signal weights, so do not infer a posting-time or first-hour rule from it
  ([LinkedIn Engineering](https://www.linkedin.com/blog/engineering/feed/engineering-the-next-generation-of-linkedins-feed)).

## Test claims before repeating them

- A format comparison is not a test of link placement. Do not claim that
  putting a link in a comment increases reach.
- Keep engagement rate and reach separate, and do not compare medians for
  tool users with averages for business pages as if they shared a population.
  A rate can change with the definition of engagement.
- Associations between replies, frequency or length and engagement do not
  establish causation or a universal target.
- Do not infer exact signal weights, hashtag counts, or a cutoff for a post's
  reach from a platform's description of ranking inputs.

## Evidence ledger

Each row says what was measured, by whom, and what it cannot show. The
verification column records whether the figure was read directly on the
source or only reported by a secondary one; an unchecked claim is
unverified, not false.

| Claim | Source and scope | Verification | Does not show |
| --- | --- | --- | --- |
| Post and counting limits | [Mastodon posting](https://docs.joinmastodon.org/user/posting/): 500 default, links count 23; [X counting](https://docs.x.com/fundamentals/counting-characters): 280 weighted characters, with a different limit for some paid accounts; Bluesky's `app.bsky.feed.post` record schema: 300 graphemes and 3,000 bytes; [LinkedIn Help](https://www.linkedin.com/help/linkedin/answer/a528176): 3,000 characters | Official, read directly | Where the LinkedIn fold falls, a LinkedIn Page post's limit, or a Mastodon instance's own limit |
| LinkedIn ranking inputs | [LinkedIn Engineering](https://www.linkedin.com/blog/engineering/feed/engineering-the-next-generation-of-linkedins-feed): the feed models what members read, like, comment on, return to or scroll past; long dwells, likes, comments and shares are embedded; new posts are embedded in near-real time and posts gaining engagement are refreshed | Official, read directly | Signal weights, a first-hour window, or that expanding a post counts |
| LinkedIn on AI-assisted posts | [LinkedIn: Keeping conversations real](https://news.linkedin.com/2026/keeping-conversations-real-on-linkedin): AI may help with writing, but posts and comments must represent the member's own voice and perspective; content that appears AI-generated and lacks a clear perspective is less likely to be distributed beyond the author's immediate network; comments posted at scale with automation tools are also acted on | Official, read directly; LinkedIn describing its own system | An independent measurement, or a ban on AI help with wording |
| Preview estimates | [AuthoredUp guide](https://authoredup.com/blog/linkedin-character-limit): about 210 characters on desktop and 140 on mobile before "see more" | Unofficial, read directly | A LinkedIn guarantee; third-party preview tools are estimates too |
| LinkedIn format medians | [Buffer engagement report](https://buffer.com/resources/state-of-social-media-engagement-2026/), a multi-platform sample whose LinkedIn share is not broken out; carousels are document (PDF) posts: carousels 21.77%, video 7.35%, images 6.52%, link posts 3.81%, text 3.18% | Vendor data, read directly | Reach, link placement, GIFs or developer adoption |
| LinkedIn business-page averages | [Socialinsider benchmarks](https://www.socialinsider.io/social-media-benchmarks/linkedin), 2025 observations from a study of 2.45 million posts from 26,000 company pages: average engagement rate by impressions was 7.00% for documents, 6.45% for multi-image, 6.00% for video, 5.30% for image, 4.50% for text, and 3.25% for links | Vendor data, read directly | Comparability with Buffer: its sample and engagement definition differ |
| Carousel clicks | [The SEO Works](https://www.seoworks.co.uk/downloads/data-led-analysis-of-linkedin-video-vs-carousels/), 114 of its own carousel and video posts on one account; each click to advance a slide raises the engagement rate | Agency data, read directly | A general carousel effect: a click is not commitment |
| Post length | AuthoredUp, 372,126 personal-profile posts over six months: 1,301 to 2,500 characters show 27% higher engagement than under 400 | Vendor data, read directly; observational | A length target: format, topic and author confounds are uncontrolled |
| Author replies | Buffer engagement report: nearly two million posts from 220,000+ accounts on six platforms, each account compared with its own baseline; posts where the account replied to comments show higher engagement (LinkedIn about +30%, Threads +42%) | Vendor data, read directly; observational, and Buffer says replies may not cause it | A reply-time budget: active posts also draw more comments to answer |
| Cross-platform effects | Same Buffer report: the reply association is positive on all six platforms, but its size varies (Threads above LinkedIn) | Vendor data, read directly | That the LinkedIn magnitude transfers |
| Page impressions by format | Socialinsider's 2025 observations: multi-image posts led for company pages with 5,000–50,000 followers (up to 1,850 impressions per post); polls led above 50,000 | Vendor data, read directly | Engagement, or a reach gain for a given post; it is bounded to company pages |
| Hacker News | [Guidelines](https://news.ycombinator.com/newsguidelines.html), [Show HN](https://news.ycombinator.com/showhn.html) | Official, read directly | Cratis's human-only policy for all HN copy is stricter than the guidelines |

The Cratis media default is an editorial choice, not derived from these format
comparisons, so agreement with them is not independent confirmation. Measure it
on Cratis's own posts with `cratis-developer-marketing`.

Format, hashtag, link-in-comment, profile-keyword and profile-graph advice from
guides without a measured source is unverified: do not repeat its specificity.
Unverified does not mean false; say it was not checked.

## Check accessibility

Describe the relevant information in image alt text and caption video. Check
text contrast on the actual asset: at least 4.5:1 for normal text or 3:1 for
large text ([WCAG contrast minimum](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html)).
Captions carry the speech and the relevant sounds ([WAI captions](https://www.w3.org/WAI/media/av/captions/)).
Use the [W3C image decision tree](https://www.w3.org/WAI/tutorials/images/decision-tree/)
when deciding whether an image is informative or decorative.

In the post text, a screen reader announces each emoji by its description and
reads a run-together hashtag as one word, so keep emoji few and out of bullets
and capitalize each word of a multi-word hashtag (#EventSourcing, an
illustrative tag). This is practitioner guidance ([Sprout Social on accessible
posts](https://sproutsocial.com/insights/social-media-accessibility/)), not a
platform rule.

## Folklore

| Claim | Status | Best source |
| --- | --- | --- |
| "LinkedIn suppresses posts with an external link; always put it in the first comment." | Not established. The format figures compare link posts with other formats, not link placement. Keeping links out of the body is an editorial default, with an exception when the reader needs the link. | [Buffer](https://buffer.com/resources/state-of-social-media-engagement-2026/) |
| "Expanding 'see more' is a ranking signal." | Not disclosed. LinkedIn models reading, dwell and return behavior and publishes no weights; it says nothing about expansion of a single post. | [LinkedIn Engineering](https://www.linkedin.com/blog/engineering/feed/engineering-the-next-generation-of-linkedins-feed) |
| "The first 60 to 90 minutes decide a post's life." | No fixed window is published. LinkedIn describes refreshing embeddings for posts gaining engagement, and names no cutoff. | [LinkedIn Engineering](https://www.linkedin.com/blog/engineering/feed/engineering-the-next-generation-of-linkedins-feed) |
| "Saves outrank likes", "use exactly N hashtags", "matching profile keywords unlocks reach." | No weights or counts are published. | [LinkedIn Engineering](https://www.linkedin.com/blog/engineering/feed/engineering-the-next-generation-of-linkedins-feed) |
| "Carousels always get more reach" / "video is always favored." | Unsupported. The document figures are engagement rates, not reach. The SEO Works reports counting slide-advance clicks in its own carousel engagement calculation; this does not establish Buffer's or Socialinsider's calculation. Socialinsider's 2025 impressions finding favored multi-image posts for company pages with 5,000–50,000 followers. | [Buffer](https://buffer.com/resources/state-of-social-media-engagement-2026/), [Socialinsider](https://www.socialinsider.io/social-media-benchmarks/linkedin), [The SEO Works](https://www.seoworks.co.uk/downloads/data-led-analysis-of-linkedin-video-vs-carousels/) |
| "Everyone should post 2 to 5 times a week." | An observational association, not a prescription. Capacity and audience differ. | [Buffer](https://buffer.com/resources/how-often-to-post-on-linkedin/) |
| "Every post must be short" / "1,300 to 2,500 characters wins the algorithm." | Both unsupported. The longer-band result is personal-profile only and correlational. | [AuthoredUp](https://authoredup.com/blog/linkedin-character-limit) |
| "Using AI to write a post kills its reach." | Overbroad. LinkedIn's statement pairs apparent AI generation with a lack of clear perspective, and allows AI help with wording. | [LinkedIn](https://news.linkedin.com/2026/keeping-conversations-real-on-linkedin) |
| "HN is a place for polished promotional replies." | Contradicted. HN prohibits generated or AI-edited comments and says the site shouldn't be used primarily for promotion. | [HN guidelines](https://news.ycombinator.com/newsguidelines.html) |
| "A logo hurts reach" / "a logo guarantees recall." | Neither has been shown for organic developer content. The Cratis mark is an attribution rule, not a growth claim. | None found |

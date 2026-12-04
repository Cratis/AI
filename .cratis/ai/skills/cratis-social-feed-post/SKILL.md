---
name: cratis-social-feed-post
description: Use when drafting, adapting or reviewing a short social-feed post for LinkedIn, X, Bluesky, Mastodon or Reddit, gathering facts and links for a person writing a Hacker News submission or comment, or choosing, branding and describing a post's media. Not for deciding release facts (use cratis-release-notes), planning channels, cadence or measurement (use cratis-developer-marketing), or writing documentation and long-form articles; this skill only adapts their content for the feed.
license: MIT
---

# Social feed post

## Contents

- What a feed post is
- When to use another skill
- How the feed treats a post
- Default path
- Capability catalog
- Stop conditions
- Before publishing

## What a feed post is

A feed post is judged before it is read. Someone scrolling sees the first two or three lines
and the first image, and decides there whether to expand it. A post therefore has to make
one point inside that preview, lead with media that explains that point, and still work on a
phone, through a screen reader and under each channel's own rules.

A post speaks for a named person or a team account. The named author decides what goes out.
On Hacker News the author also writes and edits every word.

## When to use another skill

- How long the post should be, or where to split it: `cratis-content-length`.
- Whether it reads as written by a person, and sameness across posts:
  `cratis-writing-voice-and-cadence`.
- Which channels, how often, and how to tell whether it worked: `cratis-developer-marketing`.
- The facts in a release or feature announcement: `cratis-release-notes`. This skill only
  adapts them for the feed.
- The code on a code card: `cratis-technical-examples`. A card links to the complete,
  versioned source and never stands in for it.

## How the feed treats a post

- **The preview folds the post.** Long posts are cut behind "see more". LinkedIn does not
  publish where the cut falls; it moves with device, font, screen width and line breaks, and
  third-party character estimates are unofficial planning figures. On channels with short
  limits the whole post is the preview. Write a complete thought before the cut and check the
  real preview, never a character count alone.
- **The first image is seen before the text is expanded.** It does the opening's job: one
  idea, readable on a phone.
- **Formatting depends on the destination.** Where Markdown renders literally, use plain
  text. Reddit text posts support native Markdown; use it only when it helps and the
  subreddit allows it. Never substitute pseudo-bold or pseudo-italic Unicode letters:
  screen readers may spell them out or skip them, and search may not match them.
- **Media travels without its post.** Images, documents and clips get saved, reshared and
  screenshotted away from the text, so attribution has to sit on the asset itself.
- **Ranking inputs are described; weights are not.** LinkedIn says its feed models what
  members read, like, comment on, share, return to and scroll past, with long dwells among
  the modeled actions, and refreshes its representation of posts gaining engagement. It
  publishes no weights, no first-hour window, no hashtag count and no link penalty, and does
  not say that expanding a post counts. Never write or plan as if any of those were known.
- **AI help is allowed; a missing perspective is not.** LinkedIn allows AI help with wording
  but says a post must represent its author's own voice and perspective, and that content
  which appears AI-generated and lacks a clear perspective is less likely to be distributed
  beyond the author's immediate network. That is LinkedIn describing its own system, not an
  outside measurement. Hacker News goes further (see Channels in the capability catalog).
- **Each channel counts differently.** Weighted characters, graphemes and bytes, and
  server-set limits all exist; check the destination before handing a draft over.

Read [feed limits and claims](references/engagement-evidence.md) when checking a limit, a
preview estimate, a format comparison, a ranking or engagement claim, or accessibility.
Its Folklore table lists common claims and what the sources do and do not support.

## Default path

Confirm the destination before drafting or editing. **Skip the drafting steps below for the
Hacker News part of any request**, even when adapting existing copy. Hand the author only
verified facts and original source links, including facts they can use to answer questions.
Never supply a title, submission copy, edits, or a comment or reply draft. For Show HN, check
that readers can try the work; if they cannot, it is not ready for Show HN. Flag anything you
could not verify instead of assuming it is ready.

1. **Collect the inputs.** The destination's rules, the facts from their owning source (release
   notes, documentation, a tested example), the account, the named author, and the one point
   the post makes. For a feature claim, open the owning feature skill or release notes first. Carry over the default, whether it requires opt-in, and any limit that qualifies the claim. The request alone is not evidence. Done when the rules are known, every claim maps to a source, and the author
   is named; otherwise stop (see Stop conditions).
2. **Write the opening.** Draft directly unless the owner chose Direct Content Studio (see
   Direct Content Studio in the capability catalog). Lead with a complete, specific, true
   proposition: what shipped, what broke, a number, or a task the reader is stuck on. Put
   the problem before any type or product name. Done when the preview alone gives the reader
   a reason to expand; if that depends on the line after the cut, rewrite the opening.
3. **Choose the media.** On LinkedIn, lead with at least one asset that explains the point,
   picked from Media in the capability catalog, or decide on text-only and note why with the
   draft. Done when the asset choice or the text-only note is with the draft.
4. **Make the asset publishable.** Cratis mark placed for the format, screenshots framed,
   alt text that carries the idea, captions on video, readable contrast. Capture or
   regenerate a screenshot or recording of a Cratis tool with `cratis-product-screenshots`
   first. Done when the post still makes sense with every image removed.
5. **Format for the destination.** On plain-text channels, omit Markdown and put blank lines
   only between paragraphs. On Reddit, follow the subreddit's rules and preview any native
   formatting. Keep one line of argument and put any hashtags on the last line. Done when
   formatting reads as intended without any pseudo-formatted characters.
6. **Place links and the ask.** On LinkedIn, no external link in the body unless the reader
   needs it; no engagement bait. Done when every link has a reason to be where it is.
7. **Size and voice.** Settle length with `cratis-content-length` and run the voice review
   with `cratis-writing-voice-and-cadence`; no rewrite may change a claim. Done when the
   named author has reviewed the perspective the post speaks in.
8. **Check the real preview.** Mobile and desktop composer preview, and the destination's
   current limit. Done when the opening thought is whole on mobile and the draft fits.
9. **Hand over.** Give the author the draft, assets with alt text, text-only or link-placement
   notes, open questions, and a reply plan. If using Direct, follow its human approval and
   handoff steps. The agent stops at handoff.

## Capability catalog

### Post parts

- **Opening (hook):** the first complete thought, inside the preview; every post. A brief
  opening sentence is a hook doing its job: don't smooth it into a longer, rounder sentence
  during an edit or lengthen it until its thought drops below the cut.
- **Problem before identifier:** "A report rebuild no longer takes the site down" before
  "OrderTotals now replays in the background" (names here are illustrative); whenever the
  post is about a named type, feature or product a scroller has no reason to know yet.
- **First-hand account:** only what the named author actually saw or did; never presented
  as witnessed when it was not, and an illustrative scenario says so.
- **Body:** one line of argument that supports the opening; one point per post.
- **Plain fragment list:** short, plain lines inside that one line of argument, when an announcement
  lists what shipped.
- **Blank line:** separates paragraphs and nothing else, because each one spends preview
  space.
- **Emphasis:** comes from what is said first and where lines break. A point that needs
  visual weight goes in an image with its own alt text.
- **Emoji:** few, at the end of a sentence if at all, never as bullets or emphasis: a screen
  reader announces each one by its description, and the voice review flags emoji bullets.
- **Hashtags:** last line, never mid-sentence; default one or two that name the subject (a
  Cratis default; no source supports a particular count). Capitalize each word of a
  multi-word tag (#EventSourcing) so a screen reader reads the words apart.
- **Thread of posts (X, Bluesky, Mastodon):** not a default. When one post can't hold the
  point, link the complete piece instead; settle any split with `cratis-content-length`.
- **Closing question:** only when it follows from the argument and the author wants it
  answered.
- **Engagement bait:** never ("Repost if…", "Tag someone who…", "Agree?").
- **Body link on LinkedIn:** out of the body by default, because a post should be worth
  reading without the click; in the body when the link is what the reader needs, such as
  the runnable sample the post is about. Never explain the placement in the post or present
  it as an algorithm fact; it is an editorial default.
- **Link as the post:** on channels where the link is the submission (Hacker News, a Reddit
  link post, a blog cross-post), the link-placement default does not apply.
- **Mention or tag:** only people and accounts the author has approved; the agent never adds
  one at publish time.
- **Length:** decided by the post's job with `cratis-content-length`. Vary it with the
  material: a short one-point post and a longer worked example both belong in a feed, and a
  feed where every post is the same length reads as a template. Never pad to a limit.
- **Limitations:** any limitation the post's claim depends on is stated, not implied.

### Media

On LinkedIn a Cratis post leads with at least one asset by default. That is an editorial
default and an open hypothesis Cratis is measuring, not a proven effect on reach. Pick the
asset by what it has to explain:

- **Text-only:** one sharp point an asset would add nothing to; a decision made on purpose
  and noted with the draft, not what happens because nobody made an image.
- **Code card:** one mechanism a developer can read in a few seconds; links to the complete,
  versioned source.
- **Multiple images:** the opening names several layers, such as a command and the event it
  produces; never split one idea across two posts to fit one image.
- **Document (carousel):** a sequence, such as steps, a before-and-after or a decision walked
  through page by page; the claim on the cover, one idea per page.
- **GIF or screen recording:** when the motion is the point; the first frame makes sense on
  its own.
- **Video:** real behavior shown end to end, captioned so it works with the sound off.
- **Screenshot:** the unchanged capture inside a branded frame.
- **Stock photo or decorated title card:** explains nothing, so it does not count as the
  leading asset.
- **Other platform formats (poll, event, native article):** not a Cratis default; ask the
  account owner before using one.

### Branding

Every image, card, document page, GIF, video and screenshot Cratis publishes carries the
Cratis mark, for attribution once the asset is separated from its post. This is an
attribution rule, not a reach or recall claim. An asset without the mark is not ready.

- **The mark itself:** the official mark file from the account owner, unaltered (not
  stretched, cropped, recolored, redrawn or animated), large enough and with enough contrast
  to read on a phone. Ask for the file when it isn't supplied; never recreate it.
- **Card or image:** a brand row, a strip along one edge that holds the mark.
- **Document:** on the cover and in the same spot on every page after it.
- **GIF:** on every frame, because the feed can show any frame.
- **Designed video:** a persistent corner mark, clear of player controls and captions.
- **Screenshot or screen recording:** framed, never stamped. Painting a logo over captured
  pixels changes what the capture shows.

### Accessibility

- **Alt text:** on every image; describes the idea the image carries, never the logo.
  Decide informative versus decorative before writing it.
- **Captions:** on every video; carry the speech and the relevant sounds.
- **Contrast:** text on an asset meets at least 4.5:1, or 3:1 for large text, checked on the
  actual asset.
- **Without media:** the post makes sense with every image removed.

### Channels

Rewrite a draft for its destination rather than cross-posting it; for Hacker News, follow
only the fact-gathering branch above. X, Bluesky and Mastodon want something shorter: one
finding, offered as part of a conversation rather than a broadcast.

- **LinkedIn:** up to 3,000 characters for a member's post; LinkedIn doesn't say whether a
  Page post differs, so check the Page composer for a team account. The fold is
  unpublished, so plan to the conservative mobile preview and confirm in the composer;
  asset-led; links out of the body by default.
- **X:** 280 weighted characters for an ordinary post; URLs, emoji and some Unicode ranges
  count differently, so use the composer.
- **Bluesky:** 300 graphemes and 3,000 UTF-8 bytes; check both when the text has emoji or
  combining characters.
- **Mastodon:** 500 characters by default, but each server sets its own, so check the
  destination instance; every link counts as 23 characters. Context and hashtags go in the
  post, because hashtags are how others find it; alt text on every image.
- **Reddit:** check the subreddit's rules first; answer the question the community asked
  with a reproducible example, disclose project affiliation, and preview native formatting.
- **Hacker News:** the author writes and edits all copy; the agent gathers facts and links
  only. HN prohibits generated submissions, automated posting, and generated or AI-edited
  comments. The author uses the original source and usually its original title, does not
  use the site primarily for promotion, and does not solicit votes or comments.
- **dev.to, Hashnode or a blog:** the complete tested piece with its prerequisites and a
  canonical link, not a teaser.
- **YouTube:** a title and thumbnail that match what the video shows.

### Direct Content Studio

Choose this handoff only for a LinkedIn post the owner wants managed in Direct and has
explicitly authorized you to work on there. Otherwise hand over the draft directly. When
using the Direct MCP server, read `direct://guide/content` for the workflow and tool usage.

- **Brief:** use the configured voice and LinkedIn account; brief a new piece with the reader,
  one point, verified facts, and their sources, or use the existing piece. Briefing alone
  does not generate a draft.
- **Draft:** request the first draft only with approval to use AI capacity. Check draft status
  for the text or failure; revise existing text rather than requesting generation again.
  If drafting is unavailable, give the author a draft to record in Content Studio.
- **Approval:** after the editorial checks, request approval of the exact text and account
  and give the author the approval link. Only the author can approve; a pending request is
  not approval, and changing the text or account requires fresh approval.
- **Handoff:** when the current copy is approved, hand off that exact copy. The author posts
  it manually; neither the agent nor Direct publishes the LinkedIn post.

### Claims

- **Hard limits:** the platform's published numbers; check the destination.
- **Preview estimates:** unofficial planning figures; the composer preview decides.
- **Vendor engagement data:** observational associations within one vendor's population;
  never present it as reach, as causal or as a universal target.
- **Technical claims:** only what the underlying source supports.
- **Folklore** (link-in-first-comment, first-hour windows, hashtag counts, save weights,
  "see more" as a signal): not established; never repeat it as fact.

### After publishing

- **Replies:** plan time for the author to answer comments; posts with author replies show
  higher engagement in vendor data, which does not show that replies cause it.
- **Reply drafts:** only outside Hacker News, the agent may draft an answer for the author
  to rewrite and send. It never replies on anyone's behalf.
- **Measurement and cadence:** `cratis-developer-marketing`.

## Stop conditions

Nothing is ever published, scheduled or replied to by an agent. Drafting a post doesn't
authorize publishing, scheduling, tagging, mentioning, uploading or replying, because each is
a public statement in someone's name.

Stop and ask when the account owner, the author's perspective, the evidence behind a claim,
an asset's permission or its branding is unresolved, or when the post needs a format outside
the media catalog.

## Before publishing

For drafts on channels other than Hacker News, check:

- On LinkedIn, the post leads with at least one asset that explains something, or text-only
  was chosen on purpose and noted.
- Every image, document page, GIF frame and video carries the Cratis mark, and screenshots
  are framed rather than stamped.
- The opening thought is complete inside the preview on mobile as well as desktop.
- No pseudo-formatting or literal Markdown; on Reddit, native formatting renders as intended.
- On LinkedIn, no link in the body unless the reader needs it there, and no engagement bait.
- Every image has alt text, every video has captions, and the post makes sense with the
  images removed.
- Every technical claim is one the underlying source supports, and any limitation the post
  depends on is stated rather than implied.
- The draft fits the destination's current limit.
- The named author has reviewed the perspective the post speaks in.

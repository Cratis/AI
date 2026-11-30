# Asset and formatting checks

## Brand every asset with the Cratis mark

Every image, card, document page, GIF, video and screenshot Cratis publishes carries the
Cratis mark. The reason is attribution. Media gets saved and reshared away from its post, and
the mark is what still says where it came from. The mark is not a claim about reach.

- Use the real mark, unaltered: not stretched, cropped, recolored, redrawn or animated.
- Make it large enough, with enough contrast, to read on a phone.
- Place it for the format: a brand row on a card or image; on a document's cover and in the
  same spot on every page after it; on every frame of a GIF, because the feed can show any
  frame; as a persistent corner mark on designed video, clear of player controls and captions.
- Screenshots and screen recordings are framed, never stamped. The capture sits unchanged
  inside a branded frame, because painting a logo over captured pixels changes what the
  capture shows.
- Leave the logo out of alt text. Describe the idea in the image.

An asset without the mark isn't ready to publish.

## Never use Unicode pseudo-formatting

The feed renders no Markdown, so `**bold**` and `# heading` arrive as literal characters.
Third-party tools offer a workaround: "bold" and "italic" letters built from Mathematical
Alphanumeric Symbols, the characters that look like `𝗕𝗼𝗹𝗱` and `𝘐𝘵𝘢𝘭𝘪𝘤`. Don't use them.

Assistive technology cannot read them reliably. A screen reader may spell out "mathematical
bold capital T" letter by letter, or skip the word. They use different code points from
ordinary letters; search behavior depends on the platform's normalization.

Emphasis in a plain-text feed comes from what you say first and where the lines break. A point
that needs visual weight belongs in an image with its own alt text.

Keep to one thread per post. An announcement can still list what shipped as short, plain
fragments inside that thread. Blank lines separate paragraphs and do nothing else, since each
one uses preview space. Hashtags go on the last line, never mid-sentence. No source supports a
particular count; our default is one or two that name the subject.

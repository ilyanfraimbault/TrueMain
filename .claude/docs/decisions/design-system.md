# Design system

## Coloured light behind the cards, team colours (2026-12-27)

**Asked for by the product owner in #2966**, who found the first pass cleaner but too grey next to the same two
competitors. It adds to the entry below and changes two of its lines.

- **The light is behind the cards, never on them.** The app's chrome (`ambient-shell`), its pane and the site's page
  (`ambient-page`) carry a rose-gold light with a touch of gold; the draft takes its two teams' colours, each from its
  own side (`ambient-sides`); the ranked card one corner in the rank's colour (`ambient-rank`). Never violet.
- **No grey ground.** The product owner refused the neutral charcoal ("trop gris"). The whole `ink` ramp and the ladder
  are now a very dark plum of rose gold's family: page `#0c080a`, recessed `#110b0e`, surface `#1a1217`, raised
  `#281c23`, interactive `#38262e`, with `--ui-text-dimmed: #9a8a90` (5.6:1 on a card) and `--ui-text-muted: #b0a0a6`.
  `surface` is lit from its top in rose gold instead of white. This reverses the "unrelated in hue" half of the
  2026-08-10 entry; the ground stays much darker than the `mauve` it withdrew. The admin keeps its charcoal.
- **Curves on the KPI tiles are always rose gold**, deeper when the figure is under its reference, never grey.
- **A match row keeps a wash at its left only**, from 22–24 %, and none of the surface's rose light, which made a win
  read as a defeat. A row tinted across in its result was tried and refused by the
  product owner: a page of them reads as a wall of blue and red.
- **An opened match reads by side.** The team headers are bands and the damage bars take the side's result colour,
  where the bars were rose gold.
- **An LP move is in the result colours**, on the row, the ranked card and the dashboard: it is what a game was worth.
  This narrows "a figure is neutral" below; rates, KDA and differences stay neutral.
- **The performance score is a ring** (`ScoreRing`), gold from 75, rose gold from 60, deep rose under it, with the MVP
  crown or the ACE rosette inside it on a row. The "Perf" label is gone,
  and the tooltip says the score and the placement only: the sentence explaining what the score is was refused.
- **The active sidebar entry and the primary solid button are gradients** of the accent.
- **A drafted card has a stronger tier wash** (58 %, from 42 %). No line in the team's colour on or under it: #2944
  withdrew it.

## Raised cards, neutral figures, one title style, one box less (2026-12-27)

**Asked for by the product owner in #2966**, after comparing the app with two competitors whose screens read
cleaner. Applied to the tokens the site and the desktop app share, so both follow.
The grey values below were replaced the same day by the entry above.

- **A card is lighter than what it sits on.** `surface` was a translucent `ink-950` pane: over the app's own pane it
  came out darker than its ground (1.03:1), so only its hairline drew it. It is now an opaque step of its own,
  `--ui-bg-surface: #1c1c21` (1.16:1 on the page, 1.13:1 on the app's pane), faintly lit from its top. The ladder has five steps: page
  `#0b0b0d`, recessed `#0f0f12`, surface `#1c1c21`, raised `#23232a`, interactive `#2c2c34`. `surface-blur` is what
  turns the pane translucent, over art only. The KPI tiles on a banner keep their dark fill: they sit on a picture.
  This revises the UI refresh (2026-10-07), which had made `surface` the KPI tile's material.
- **`--ui-text-dimmed` is `#8a8a94` and `--ui-text-muted` `#a0a0aa`**, so dimmed clears AA on the four resting steps
  (5.0:1 on a card, 4.6:1 on a chip) and muted stays a step above. This replaces the site's `#82828c` (2026-12-07).
  The admin keeps its own ladder and its `#82828c`: its cards did not move, and the two copies no longer match on purpose.
- **A figure is neutral.** White above average, muted around it, dimmed below, on every rate, KDA, score, LP move and
  difference. Rose gold keeps brand, interaction, selection and what is drawn (meters, curves); gold keeps the MVP
  crown and the OTP pill. This reverses #1096 for figures: with a rose number in every row, the accent marked nothing.
  The rate bands and their thresholds (`rate-tone.ts`) are unchanged.
- **One title, one label, no capitals.** A card or section title is `section-title` (14 px, semibold, white, sentence
  case) inside the card it names. `stat-label` is 12 px in sentence case and table headers follow. Badges (OTP, the
  verdict pill) and spell keys stay in capitals.
- **One box less.** An opened match is one card with its row: its tabs hold sections parted by space and hairlines
  instead of `surface` panels on a recessed well. Tiles inside a banner and the build panel's sections stay (#2813).

## Functional text has an 11 px floor, `text-2xs`; the design lint waives Inter and the wordmark (2026-12-14)

**Decided by the product owner in #2721** (related calls on #2758: the 10 px labels go to 11–12 px, they were
never a settled choice; `overused-font` is waived because Inter is settled, #1709). Applied in #2758's PR.

- **One named step under `text-xs`.** `--text-2xs` (11 px, 16 px line height) in `theme.css` gives `text-2xs`,
  and `stat-label` reads it. Every 9–11 px arbitrary size on the site and the shared layer — table headers
  (`UTable`'s `th`, `TableSortHeader`), stat labels, axis ticks, chips, the OTP pill and the verdict pill,
  `UBadge`'s `xs`/`sm` sizes (8 and 10 px stock) — is `text-2xs`. A short line read as text (the Truemain
  score's breakdown, "last played") takes `text-xs`: the detector's body-text floor is 12 px. `text-2xs` is
  declared to tailwind-merge (`ui.tv.twMergeConfig`) so it replaces a slot's stock size instead of sitting
  beside it.
- **What the step costs a phone table, it takes back from the header.** At 11 px the list tables' headers
  widened the short columns enough to push the truemains row's OTP pill under the main champion's portrait at
  375 px, so under `@xl` a header is tracked `0.06em` (`0.12em` from `@xl`), the OTP pill drops its tracking and
  a side of padding, and the row's flag-and-pill line tightens to `gap-1`: the player's name now shows more
  than before at 375 px.
- **Kept under 11 px on purpose:** a leaderboard place of six digits or more under `@xl` (8 px), where a larger
  glyph no longer fits its fixed slot. Skill keys on a spell icon (`ItemRankBadge`, a 14 px pill now) and the
  champion level on a match row portrait take `text-2xs`. The desktop app's own compact surfaces (overlays,
  draft chips) and the `/download` scenes that redraw them are #2812.
- **The design lint's waivers** live in `web/.impeccable/config.json`, their reasons in `docs/ci.md`:
  `overused-font` for Inter (#1709) and `gradient-text`, whose only use is the wordmark's rose→gold sheen
  ("True" in `AppWordmark`). A finding that is not a settled call stays visible. `nested-cards`
  joined them in #2813 (next entry).
- **`/download`'s in-game steps dim by colour, not opacity.** A step the scroll has not reached took
  `opacity-35`, which set its title and copy at 3.1:1 and 1.7:1 on the page; its title steps to `text-muted`
  and its copy to `text-dimmed` instead, both AA.

## Tiles inside a card stay; a selected draft card is its ring alone (2026-12-14)

**Decided by the product owner in #2813** (calls 1 and 3), on the structural findings #2758's design lint left
open.

- **Nested cards are kept.** The KPI tiles inside the champion and profile banners, the build panel's sections,
  the Truemains rows and the drawn draft board inside `/download`'s scene frame are tiles grouped by the card
  that holds them, on purpose. The design lint waives `nested-cards` as a whole rule
  (`web/.impeccable/config.json`, reason in `docs/ci.md`): `detect` matches a finding by neither selector nor
  element, so it cannot waive one page's nesting and keep another's. A new nesting is a review call, not a
  lint one.
- **The selected `DraftCard` drops its glow.** Its `selected` state was `ring-2 ring-primary` plus a zero-offset
  `shadow-[0_0_20px_-8px_rosegold-400]`; it is the ring alone, which is the selection mark #1671 decided, and the
  glow was the kind of decoration #2552 withdrew. The `/download` drawing of the draft board
  (`LandingDraftDemo`) drops the same glow on its selected card and its top suggestion, so the drawing keeps
  matching the app. The opponent's faint ring and the drop target's neutral one are unchanged. Since #2836 the
  page renders the app's own `DraftSuggestionCard`, so the focused suggestion is its ring alone in the app too.

## Rose gold keeps one meaning: result colours named, S tier in bright gold, below-average text dimmed (2026-12-14)

**Decided by the product owner in #2721 (calls 5, 6 and 11) and #2724**, closing what #2730 left open. Applied in
the #2730 PR.

- **Result colours are the one named two-hue exception.** `--color-result-win` / `--color-result-loss` say which
  side won a game: the match row's wash and Victory/Defeat label, the match detail's team headers and chip, and the
  matchup spread's red-to-blue wash, kept as is (`product-matchups.md`, 2026-10-22). They stay their own tokens,
  not `--color-ally` / `--color-enemy`: a result is not a side of the client's draft. A stat that is good or bad
  never takes them; it reads on the one-sided data axis. Written into `DESIGN.md` as *The Result Colours
  Exception*.
- **The tier ladder leaves rose gold.** `--color-tier-s` is a bright gold (`#f9d457`), `--color-tier-a` keeps
  its gold. In the directory, the S letter and a decisive win rate sat 300 px apart in the same `rosegold-400`,
  and most of a Master+ first page is S or A, so the Tier column read as a second rose pattern. The tokens
  moved, so every surface followed: `TierBadge`, the OG cards (`THEME_HEX`), `PlayerPerformance`'s
  "Exceptional". Revises the "medal ladder is back" bullet of the 2026-08-11 entry below.
- **The match row's 3 px result bar only where the label is hidden.** From the `@[39rem]` container tier the row
  shows Victory/Defeat, and the bar goes (`@[39rem]:hidden`); under it the bar is the only result mark beside
  the wash, so it stays. It is data, but it has the shape of the accent stripe the UI refresh rejected
  (2026-10-07), so it is drawn only where nothing else says the result.
- **Below-average text is `text-dimmed`.** `--color-data-bad` (`ink-500`) and `--color-data-bad-dim` read
  3.2–3.7:1 and 4.1–4.7:1 as text, under or at the edge of AA, darker than the labels around them since #2719.
  They stay for fills (`MetricBar`, 3:1 is the bar for graphics); every below-average figure — `rate-tone`'s
  win rate, `StatBlock`'s `bad`, negative deltas and synergies, lost LP, in both apps — is `text-dimmed`.
  Decisiveness is drawn on the good side only; flooring both greys at AA (option b) would have merged them.
- **A rate is toned from the percent it prints** (#2724). `winRateTone`, `winRateBand`, `pickRateTone` and
  `banRateTone` round through `printedPercent` (the same `toFixed` as `formatPercentage`, whole percent by
  default, a `digits` argument for a caller printing decimals) before banding. Two cells printed "53%" share a
  tint, and a value printed "50%" is never coloured, so a colour never says something the figure does not. The
  directory prints the raw rate but judges the sample-shrunk one (`shrunkWinRateTone`): the shrunk rate sets how
  loud, the printed one which side, and a disagreement reads as average — the shrinkage prior is the field rate,
  not exactly 50%.

## Dimmed text clears WCAG AA on the resting surfaces: `--ui-text-dimmed` is `#82828c` (2026-12-07)

> ⚠️ **The site and the app moved to `#8a8a94` on 2026-12-27** with a lighter ladder (#2966, top entry); the admin keeps this value.

**Decision:** both apps define `--ui-text-dimmed: #82828c` beside the elevation ladder (the site's `theme.css`
`:root` block, the admin's `.dark` copy) instead of inheriting Nuxt UI's `neutral-500` — #2719.

- **Why.** Nuxt UI resolves `dimmed` to `neutral-500`, our `ink-500` (`#6a6a74`): 3.68:1 on the page, 3.47 on
  recessed, 3.21 on raised, 2.89 on the hover step. That grey carries the 10–12 px label of every figure
  (`stat-label`, the `UTable` header), the placeholders and the metadata, so the whole labelling layer sat under
  the 4.5:1 WCAG AA minimum. The 2026-12-07 UI audit traced 22 low-contrast hits over 15 site pages, and most of
  the admin's, to this one grey.
- **Why this value.** `#82828c` is the lowest grey that clears 4.5:1 on the three resting steps (5.17 page, 4.87
  recessed, 4.51 raised); only the transient hover step stays under (4.06). It is set once on the token, so the
  call sites keep saying `text-dimmed`. Pointing the token at `ink-400` would pass on every step (4.57 on hover)
  but would merge `dimmed` into `muted` and leave the text ramp a step short.
- **Not moved with it.** `--color-data-bad` keeps `ink-500`: it is the bottom of the one-sided data axis (#1096),
  a separate call (settled 2026-12-14 above: it stays for fills, below-average text takes `text-dimmed`). The footer's build stamp keeps its extra `opacity-70`: it tells the team which build is on
  screen and is not copy for the reader.
- **Keep the two copies in step.** The admin's palette is a hand-kept copy of the site's, so a change to this
  value is a change to both files.

## The lane verdict and the death count are on the data axis; win/loss and the OTP pill read tokens (2026-12-09)

**Decision:** three measurements that had taken a second hue go back on the one-sided data axis (#1096), and the
remaining raw Tailwind hues on result and OTP marks become theme tokens — #2730, from the 2026-12-07 UI audit.

- **Lane verdict** (`utils/lane-verdict.ts`, the matchup page's badge): "Very good" / "Good" are `primary`
  (`subtle` / `soft`), "Even" / "Bad" / "Hard" are `neutral` (`subtle` for "Hard"). Nuxt UI's stock `success` /
  `warning` / `error` had painted it green, amber and red — the only such colours on `/matchup`, 20 px under a
  figure already on the axis. The variant, not a hue, carries how decided the call is.
- **Deaths** on the match row and the scoreboard line take the line's own colour, like kills and assists. They
  were always `red-400`, a 0 in a win included: a measurement coloured by its kind, borrowing the "Defeat" red.
  The K/D/A position says which number it is; the KDA ratio keeps its `rate-tone` colour.
- **Win/loss colours are tokens**: `--color-result-win` / `--color-result-loss` (`theme.css`, the former
  `sky-400` / `red-400`), read by `result-tone.ts` only. They name which side won, not a measurement, so they
  stay outside the data axis as before. The washes and chips, formerly the `-500` shades at 12-15 %, now take
  the same token at the same opacity — no visible change. Whether they should merge with `--color-ally` /
  `--color-enemy` was asked in #2721; call 5i keeps them as the named result colours (2026-12-14, entry above).
- **The scaling verdict** ("Early game" / "Scales late", champion page) is a neutral soft badge: early or late is
  a play pattern, not better or worse, so it gets neither the accent nor `text-warning`.
- **The OTP pill and verdict** (`OtpBadge`, `dedication/Verdict`) and the scoreboard's gold icon wear
  `--color-gold`, the design system's one gold, instead of a hard-coded amber.
- **Not moved.** The build order's red undo marker is an event state (a purchase cancelled), not a measurement.
  The match row's result bar, the matchup spread's red-to-blue wash and the S tier letter sharing rose gold with
  `--color-data-good` were settled by the product owner on 2026-12-14 (entry above).

## Eyebrows stay on inner pages; the home page and `/download` are the exceptions (2026-12-14)

**Decided by the product owner in #2721 (call 7, option a), reading #1709 and #2552 together.** The log read two
ways: #1709 kept rose eyebrows, #2552 dropped them from the home page and #2707 from `/download`, while the home
panels' titles kept the uppercase tracked capitals of an eyebrow.

- **Inner pages keep the eyebrow.** `PageHeader` still requires its `eyebrow` (e.g. "Meta" on the tier list,
  "Builds & stats" on `/champions`); a new inner page sets one.
- **The home page and `/download` carry none.** They are landing pages, read top to bottom, where an accent label
  over every heading is the template #2552 removed.
- **A home panel title is a sentence-case heading**, `text-sm font-semibold text-highlighted` ("Top of the tier
  list", "Top truemains"), never `text-xs uppercase tracking-wide`, the eyebrow's shape in grey.


**Decided by the product owner in #2552, withdrawing the home page's star field (#1983) and eyebrows.**
Visitors read the home page as AI-generated, and it carried most of the patterns that read that way: an
accent label above every heading, a two-tone slogan ending in a full stop, icon stat chips, particles drifting
under the whole page, a glow behind the app capture, a closing CTA band. Each was a default, not a choice.

- **The eclipse stays.** It is the brand's signature and the product owner wants it; a champion splash was
  tried in its place and rejected. It keeps its own sparse stars inside the hero; the separate star field
  under the rest of the page is gone, and with it the `stars` variant has no caller on the home page.
- **Plain, concrete copy.** The headline says what the site does differently (builds from true mains' games),
  sections are titled by what they hold ("Patch 16.22", "Desktop app"), and the home page carries no eyebrow.
- **Clean is not decoration.** Dark, rose gold, Inter and keycap surfaces stay. What goes is effects that carry
  no information. A future "make the home page feel premium" reaches for typography and real data, not more
  glows.

## The rose-gold-only surface rule is reversed: neutral surfaces, a scarce accent, and a data axis of its own (2026-08-10)

**Decided in #1060 (part of the #1059 redesign), reversing the "surfaces are rose-gold-only" rule that
`main.css` had carried as the successor to an earlier emerald-only one.** The old rule paired a warm accent
(`rosegold-400 #e58f83`) with a warm neutral (`mauve-900 #211d1e`) and forbade any second hue on a surface.
The accent therefore sat on a background already halfway to its own colour, so nothing separated: the site
read as one flat warm mass. What replaced it:

- **`ink` replaces `mauve`** — a near-neutral, faintly cool charcoal. The `rosegold` ramp is **unchanged**;
  it simply reads far more saturated once nothing around it is warm. The fix was never the hue.
- **Rose gold is scarce on purpose**: brand and interaction only (logo, active nav, focus rings, primary
  buttons, links, selected states, the hero accent word). It never colours a data value and is never a
  generic surface tint. Scarcity is the whole mechanism — an accent applied to everything is not an accent.
- **Measurements get their own cold→warm axis** (`--color-data-*`: teal good → neutral → amber bad), and
  unlike the `--color-stat-*` tooltip vocabulary it **is** allowed as `bg-*` / `ring-*` / `border-*`. The
  former rule banned semantic colour on data outright, which on a stats site gave away half the legibility:
  a 52% and a 9% rendered identically. Green/red was rejected rather than overlooked — `rosegold-500
  #d9736c` is itself a desaturated red, and a red "loss" beside the accent in a dense table is a coin flip
  to read. Teal and amber share no hue with the brand, so a coloured number can never be mistaken for an
  interactive one. The activity heatmap moved onto this axis at the same time, retiring the #927 reasoning
  that a second hue on the grid would be an intrusion.
- **The tier ladder rides the same axis.** Its medal metaphor (rose-gold → gold → silver → bronze → iron)
  broke twice over once amber meant "bad": A and C read as warnings, and `tier-s` was *literally*
  `rosegold-400`, giving the best tier the brand colour and no comparative meaning at all.

> ⚠️ **`surface` replacing `glass` was itself revisited on 2026-10-07** — see "The UI refresh" at the end.
>
> ⚠️ **The two bullets above were reversed on 2026-08-11 — see the entry below.** The cold→warm data axis and
> the teal tier ladder are gone; measurements are rose gold again and the medal ladder is back. Everything
> else in this entry (ink surfaces, the four-step opaque elevation, `surface` replacing `glass`, dark-only)
> still stands.
- **`surface` replaces `glass`** at all 55 call sites plus the global `UCard` / `UBadge` themes. Translucency
  everywhere meant nothing was ever *on top of* anything. Paired with it, the elevation ladder was
  un-flattened: `--ui-bg-muted` and `--ui-bg-elevated` had both pointed at `neutral-800`, so the whole app
  had two levels — page and not-page — and depth had to be carried by borders that were themselves
  translucent. There are now four distinct opaque steps. `glass` is removed outright: it was kept at first for
  the home hero, but the hero's own search field reads better solid against the eclipse, which left the
  utility with no call site — and a material the docs call load-bearing with nothing using it is how a design
  system starts lying about itself.
- **A second family carries the numbers.** `--font-mono` had been deliberately aliased to Inter; it now
  points at Geist Mono, used by the `stat-value` / `stat-label` utilities. The old scale put a value and its
  label one step apart (`text-sm` over `text-xs`, same family, same weight), so a dense row read as noise.

## Measurements are rose gold again: the cold→warm data axis is withdrawn (2026-08-11)

> ⚠️ **Reversed for figures on 2026-12-27** (#2966, top entry): a number is neutral, the axis stays for meters and
> curves. No second hue came back.

**Decided by the product owner in #1096, reversing two bullets of the #1060 entry above** — the `--color-data-*`
cold→warm axis and the teal tier ladder. Everything else #1060 shipped (ink surfaces, four opaque elevation
steps, `surface` over `glass`, dark-only, the scoped eclipse) is untouched and stays.

The teal was doing what a two-hue scale is meant to do. The call was not that it failed at its job, but that
the site should read as rose gold and should not carry a cyan it never wanted. Recorded plainly because the
#1060 reasoning is still on this page and will read as current otherwise.

- **The axis is one-sided now.** `--color-data-good` is `rosegold-400`; below average simply steps down the
  neutral ramp (`--color-data-bad` is `ink-500`). A losing win rate is *not* flagged in a warning colour, it
  is merely not highlighted. Consumers did not change — `rate-tone.ts`, `StatBlock`, `MetricBar` and
  `TierBadge` all read the same tokens, so this was a token edit, not a component sweep.
- **The medal ladder is back** (rose gold → gold → silver → bronze → iron; S moved to a bright gold on 2026-12-14, entry at the top). #1060 retired it on the grounds
  that gold and bronze are amber and amber meant "bad"; with the warm end of the axis gone, the collision it
  was avoiding no longer exists. `PlayerPerformance.vue` reads `--color-tier-*` directly, so the performance
  verdicts followed for free (the dedication ranks did too, until #1701 dropped them for the OTP/Main verdict).
- **The activity heatmap returns to rose gold / neutral**, which is where #927 had it. The sign of a period is
  now carried by *accent vs grey* rather than by two opposed hues, which puts more weight on intensity: a
  one-game losing period is a faint grey cell. That is the intended read — it is barely a signal.
  > ⚠️ **Withdrawn on 2026-09-03 — see "The activity grid answers presence" below.** The grid no longer
  > carries the win rate in its colour at all; the rest of this entry stands.
- **The top of the axis has a second step — written down in #1237, months after it shipped.** `--color-gold`
  sits above `--color-data-good` for a *standout* value: a Perfect KDA, a 75+ performance score
  (`MatchRow.vue`). It arrived with the match history and was never documented, so `DESIGN_SYSTEM.md`,
  `main.css` and this entry all described a two-tone axis the code had not had for months. The call was to
  document the step rather than retire it — the grading is right, and a three-tone read is what an op.gg-style
  row needs — and to leave it on `--color-gold` rather than mint a `--color-data-standout`: it is the same
  token the MVP crown wears, and that identity *is* the point, since the number and the accolade are saying
  the same thing. A second name for one hex is how those two drift apart. **"One-sided" is therefore a claim
  about the bottom of the axis**: there is still no opposed hue for "bad". The standout step is the one member
  of the axis that is text and small marks only — a gold fill would out-shout the accent it exists to cap.

**The cost, stated so nobody re-derives it in surprise: the accent is no longer exclusive to interaction.**
#1060's central mechanism was that rose gold meant "you can touch this" and nothing else, which is what let it
stay legible while scarce. A rose-gold number is now a *good* number, not a clickable one. Affordance has to
come from shape and position — a border, a cursor, a control's own chrome — and never from hue alone. Any
future "make it obvious this is clickable" that reaches for the accent alone will not work any more.

**The eclipse is scoped to the home hero** (`AppBackdrop.vue` moved out of `app.vue`). As a viewport-fixed
layer behind every route its corona passed *through* the champion and leaderboard tables: rows near the glow
rendered a visibly different luminance from those outside it, and a table that changes brightness down its own
length cannot be scanned. The signature is kept where the page's job is atmosphere, and dropped where the
page's job is numbers. Share cards keep the eclipse regardless of the page they were shared from — a share
card advertises the site.

**Light mode is gone** — the toggle, the five `dark:` variants, and the `.dark` scoping of the surface
tokens. It was never designed or tested (five variants in 119 files), and keeping it half-defined meant
every future token decision had to be made twice. The module has no "forced" switch — `preference` is only a
default — so the colour-mode `storageKey` was moved at the same time, retiring the `light` value a returning
visitor might still carry from before the toggle was removed.

Reviewable at `pages/dev/design-system.vue`, which is the compensating control for having no Storybook and no
SFC-mounting test setup: every colour family, elevation step and material on one screen, stripped from
production builds like the other `dev/*` playgrounds.

**Measurements are set in Inter again: the mono stat face is withdrawn.**
#1060 lifted the `--font-mono` → Inter alias and put `stat-value` / `stat-label` on Geist Mono, on the argument
that a technical face gives numbers presence and that the value/label pair needs two registers. Withdrawn by the
product owner in #1111: across a dense page it read as a second, unrelated typeface rather than as a register.
The pair keeps its separation from size, weight, casing and tracking — which was always doing most of the work —
and `tabular-nums` still aligns the columns. Geist Mono stays loaded for the few places monospace is the *meaning*
rather than a flourish: tier letters, the empty-slot glyph, hex codes on `/dev/design-system`. One edit in
`main.css` reaches every stat on the site, which is why the family lives in the utility and not at the call
sites — #1111.

## A failed icon is hollow; a loading one is solid and moving (2026-09-02)

**`SkeletonImage` backs every icon on the site, and its two placeholder states used to differ only by
`animate-pulse`** — same `bg-ink-700` fill, one animated.
That is not enough of a difference to read: when the `/_ipx` route broke in 1.20.0 and *every* icon on the
site failed, the pages did not look broken, they looked slow. Failed now renders `bg-ink-800` inside an inset
`ring-ink-700`, so a dead icon reads as an empty slot rather than as a slot still filling.
Two constraints shaped the fix. The loading fill must stay whatever `ui.skeleton.base` is set to in
`app.config.ts` (`bg-ink-700`), because this is the most numerous skeleton on the site and a drift there is
what "loading" looks like everywhere. And the distinction has to be pure CSS on the element that already
exists — a champion page carries ~470 of these, so a broken-image glyph or an extra element each is precisely
the cost `SkeletonImage` exists to avoid. The rule lives in `app/utils/icon-placeholder.ts` so it is pinned by
a test rather than by reading a template.
↳ **An icon whose source never arrives gets that same hollow box, and never a raw Riot id.** The failed state
covered an image that 404s; it did not cover a slot with no `src` at all, which is what a *failed static-data
fetch* produces — the map then resolves no id, so every icon it backs is sourceless for good. Those slots
pulsed forever (the same "broken looks slow" failure, one level up) or printed the id they could not resolve:
the matchup page showed `Spell 4` and `Spell 12` where the summoner icons belong. `isIconUnresolved` draws
"final and still empty" like a failed image; the id-derived labels are gone from the summoner and skill-order
call sites, the latter because `ItemRankBadge` already prints the Q/W/E key beside the icon. A real name is
still shown when the static data carries one and only the icon URL is missing.
↳ **Finality is declared by the caller (`settled`), never inferred from the absence of `pending`.** Most call
sites never wire their fetch state: the build tabs' leading item icon is rendered on ids alone, on purpose,
because the item map is a deferred client-only fetch that lands after the builds and gating the slots on it
reflowed the whole bar. Inferring "settled" from a missing prop would have turned that window — and every
other un-instrumented consumer of a loading map — into a hollow *failed* flash, i.e. the 1.20.0 confusion
in reverse. Only a caller that owns the fetch state can say the source is final, so only those say it.

## The activity grid answers presence, not win rate (2026-09-03)

**Decided in #1452, withdrawing the heatmap bullet of the #1096 entry above (and, behind it, the two-hue read
#927 shipped).** The grid used to spend its loudest channel on how the games went: rose for a period above
50%, the neutral ramp below it, with alpha blending decisiveness and volume. Three consequences, all of them
visible on the profile:

- Two quantities fought over one channel, so nearly every cell was a slightly different smudge and none of
  them was comparable to its neighbour at a glance.
- The card's own summary line *already* states the record and the rate, and every cell states them again on
  hover. The squares were the third telling of a fact the reader had twice, and the only telling of nothing.
- Half of a normal month rendered on the grey ramp, so the card read as switched off — for a player who had
  in fact been queueing every day.

**What the squares say now is `did this player queue, and how much`:** one rose-gold ramp, four discrete
steps, keyed on games played against the busiest cell in the series. No grey and no second hue — a losing
Tuesday and a winning Tuesday of the same size are the same tile, and the tooltip is where the difference
lives. The one exception is the per-game view, where every cell holds exactly one game and volume therefore
says nothing at all: there the step falls back to the result, so the strip keeps a shape instead of being a
flat rose bar. (#1473 later made that fallback explicit — it is chosen by the window, not inferred from
`maxGames <= 1`, which mislabelled a patch the player never queued twice a day on. The four tabs also became
three *windows* over one unit there; see `decisions/product-player-profile.md`.)

Two rules survive the change untouched: **an idle period is not a lost one** (`games: 0` keeps its own tile,
visibly clear of the bottom of the ramp — it is the one thing the payload can offer but not enforce), and
**the accent still means "above average"** where the axis is used for a measurement; the grid simply is not
measuring one any more.

The same issue fixed the layout the two-ramp read was hiding behind. The tiles were a fixed 11 px on an
`auto-fill` grid, packed left — a confetti strip floating in a card several times its own width — and #1452
stretched them (`auto-fit` + `minmax`, capped per view) into a band spanning the card, the week and patch
views dropping the square entirely for full-width captioned bands.

> ⚠️ **The stretch was withdrawn in #1479.** Once #1473 made every window a run of *days*, a stretched tile
> was a fat lozenge and eleven of them read as a row of buttons, not as a grid. The tiles are back to a fixed
> 14 px square packed from the left, identical in every window, and the captions, the legend and the coverage
> line went with the stretch: the shape of a patch is carried by the density of small squares, and everything
> that was printed around them is on the hover panel of the cell it belongs to.

A seven-row weekday calendar (columns as weeks, GitHub's own shape) was built first and **rejected by the
product owner**: these series are a month long at most, so the block stood as a narrow tower in a wide card
and forced the readout to sit beside it. The reference it was copied from works because it holds a year. The
rule that came out of it: *the shape follows the card, not the reference* — this card is a wide band, so the
grid runs along it.

The palette moved with the layout. The ramp deliberately **overshoots the rose-gold stops at both ends** —
lighter than `rosegold-400`, darker than `rosegold-900` — because a contribution grid lives on the distance
between its quietest and its loudest tile, and held inside the palette's own range the four steps were four
shades of brick.

**It runs light to dark, not dark to light.** A one-game day is a pale rose and an all-evening one is a deep
one. That is the product owner's reading of the scale — density is weight, and weight is dark — and it is
the opposite of the GitHub grid the layout was compared against, so the direction is worth stating: the
reflex when extending this is to sort the stops the other way. Its consequence is the idle tile, which can no
longer be told from the ramp by lightness alone and is therefore marked by the *absence of hue* — an
unmistakable neutral grey, still painted clearly above the card surface. It went through two rounds of being
too dark, where it read as a hole in the grid rather than as a day off, and a grid with holes in it has no
shape to compare against.


## The prose pages read as long-form copy: 16 px body, a ~68-character measure (2026-12-14)

**Decided by the product owner in #2721 (call 3, option b)**, revising the scale the #1624 entry below preserved.
`/about`, `/privacy` and `/terms` set their body at 14 px in a 654 px column, about 90 characters a line, with an
18 px h2 one small step above it: `text-sm` had been kept to migrate pixel-identically, never chosen for reading.
The shared `ui.prose` theme now sets the body `text-base` on a 28 px line (`leading-7`), `p` and `ul` held to
`max-w-[33em]` so the measure, not the card, sets the line: about 68 characters (`68ch` would still print ~84,
since Inter's `0`, which `ch` measures, is wider than its average letter). A 16 px rhythm between blocks, h2
`text-xl`, h3 `text-lg`. The cards keep their `max-w-3xl`: their 654 px column is wider than the 528 px measure.
Contained: no other page uses the prose theme, and the desktop app renders none of these pages — #2721, #2725.

## Long-form text uses Nuxt UI's prose layer, themed to the site's scale (2026-09-17)

**Decision:** `ui: { prose: true }` is enabled and the text pages (`/about`, `/privacy`, `/terms`) are written with
`Prose*` components, whose theme lives under `ui.prose` in `app.config.ts` — #1624.

- **Why.** The three pages repeated one hand-written vocabulary (`text-lg font-semibold text-highlighted` per h2,
  `space-y-3` per section, `text-sm leading-relaxed text-muted` per article). The next piece of prose (a methodology
  page, a changelog) inherits the theme instead of copying the classes a fourth time.
- **The site's scale, not Nuxt UI's.** The defaults are tuned for documentation (`text-2xl` bold h2, 20 px paragraph
  gaps, `font-medium` links, `text-pretty`). The override reproduces the pages as they were set — verified
  pixel-identical against the previous build — so the migration changed the source, not the page. The one visible
  difference kept on purpose: a hovered link shows Nuxt UI's 1 px bottom border instead of an underline, together
  with its focus outline.
- **The cost, measured** (production builds, gzip). Nuxt UI adds every prose theme to Tailwind's sources, so the
  site-wide entry stylesheet grows from 35.0 KB to 38.6 KB (+3.6 KB, +10 %) on every page. It also registers the
  ~45 `Prose*` components as *global*, which cost another +2.5 KB in the entry script; `nuxt.config.ts` turns that
  off (`components:extend`), since nothing renders MDC and the pages resolve the components at compile time —
  the entry is back to +0.2 KB (the theme in `app.config.ts`). Excluding the unused themes from the CSS with
  `@source not` was rejected: it would silently leave the next `Prose*` component a page adopts unstyled — the
  static-extraction trap `DESIGN_SYSTEM.md` already warns about.

## Page transitions are a fade-in of the content only (2026-09-18, 2026-09-27)

**Decision:** page changes animate only the page content: the new page fades in over 180 ms with a 6 px rise,
the old one leaves at once — #1621, #1714. Since #1689 (2026-09-23) this runs on Vue's `<Transition>` through
`app.pageTransition` (`name: 'page'`), no longer on the View Transitions API (`experimental.viewTransition`).

- **Why the mechanism changed (#1689).** Every page now awaits its API data in setup, under a loading bar (see
  `web-frontend-rules.md`). A view transition starts in the router's `beforeResolve` and freezes the whole frame
  until `page:finish` — the loading bar included — and drops the animation after 4 s; it had already been opted
  out on the champion page for that reason. Vue's `<Transition>` wraps the page `<Suspense>` and only plays once
  the destination has resolved, so the old page and the bar stay live through the wait, and the champion-page
  opt-out (`utils/view-transition.ts`, `plugins/view-transition.client.ts`) is gone.
- **Content only.** The header and footer sit outside `<NuxtPage>`, so they never move.
- **Never two pages at once, and no `out-in` (#1714, 2026-09-27).** A plain cross-fade shows two dense tables on
  top of each other half-way through, which reads as noise on this UI (observed on paused frames). The first
  answer was `mode: 'out-in'` with a 90 ms fade-out, but `out-in` only renders the incoming page from the
  outgoing one's `afterLeave`, and `<Suspense>` drops that callback when another navigation starts during the
  leave: clicking through the header quickly left `<main>` empty for good, in most runs of a fast tab sequence
  on production. The leave is now `display: none` — instant, so there is no window to interrupt and still no
  frame holding both pages (checked frame by frame). The 90 ms fade-out is the price.
- **Where it does not run.** Nuxt keys the page on its path, so the champion page's filter clicks and the pagers
  (same-path `router.replace`) never animate; a `prefers-reduced-motion: reduce` media query drops the fade-in,
  and `<Transition>` then swaps at once.

## Reduced motion stops pulses and layout movement, never progress spinners; skeleton pulses end after eight cycles (2026-12-09)

**Decision (#2732, from the 2026-12-07 UI audit):** under `prefers-reduced-motion: reduce`, what is decoration or
moves the layout stops; what says work is in progress keeps moving.

- **Stops.** Every skeleton pulse — `animate-pulse` (Nuxt UI's `USkeleton`, the icon placeholder, `SkeletonImage`,
  the account avatar's pending veil) and `img-skeleton` — leaving the static `ink-700` fill. The match row's expand
  (`grid-template-rows`) and its chevron swap at once. The page fade-in was already off (entry above). The rule
  lives in `web/layers/common/app/assets/css/theme.css`, so the desktop app follows it too.
- **Keeps moving.** Progress spinners: the global `i-lucide-loader*` rule and `animate-spin`. A frozen spinner reads
  as a broken glyph, and it carries meaning a skeleton does not. Do not "fix" it.
- **Bounded for everyone.** `animate-pulse` now runs eight 2 s cycles and stops, as `img-skeleton` already did
  (#2129). A skeleton below the fold waits for content that only loads once seen, so an infinite pulse kept the
  page from ever reaching rest (headless motion capture refused the champion page). The still fill keeps reading as
  loading because the failed state is a different shape (hollow, ringed), not merely a still one.
- **Why bound rather than only honour the preference.** The audit's recommendation; `img-skeleton`'s own reasoning
  (a covered skeleton should not repaint for the rest of the session) applies to every skeleton.
- Layout-changing properties are not animated by `transition-all`: list the properties that change
  (`MatchDetailPlayerSelector`'s portraits animate `box-shadow` and `opacity` only).

## One error vocabulary: a page for a dead route, an alert for a dead region, a toast for an action (2026-09-22)

**Decided in #1661.** Error reporting had drifted into three overlapping surfaces with no rule about which
applied when, so the same failure was routinely told twice. Five web pages called `useErrorToast` *and*
rendered an inline `UAlert` carrying the same `describeFetchError` line; `AccountsSeed` did the same in the
portal. The composable's own docblock called this deliberate ("complements rather than replaces"), which is
what let it spread to every page that fetched.

**The rule is one surface per kind of event, and never two surfaces for one event:**

- **Error page (`UError`)** — the route itself cannot exist or cannot render (404, 503, a fatal SSR throw).
- **Inline alert (`FetchErrorAlert`)** — one *region* of a live page failed and the rest is still usable.
  Persistent, where the missing content was. This is the default for a fetch failure.
- **Toast (`useActionToast`)** — the outcome of an action the user just took that would otherwise leave no
  trace: a link copied, a form submitted, a bulk run finished. **Never a page-load failure.** A toast
  disappears, and the message a reader most needs to re-read is the one explaining why a panel is empty.

**The refetch carve-out, built in #1668.** The one honest case for a toast on a fetch failure is a
*refetch* — a filter, sort or pager click that fails while the previous content stays on screen, where the
action needs an answer and the inline alert may be scrolled out of view. #1661 found it with no call sites
(Nuxt's `useAsyncData` resets `data` to `options.default()` in its catch, so a failed refetch wiped the content
and the alert took its place) and left it to #1668. `useRefetchFallback` (`web/layers/common`) now keeps the
last payload a request *succeeded* with and splits the failure in two: nothing to keep (the first load) →
`error`, the inline alert, no toast, unchanged; previous payload standing in → `staleError`, reported **once**
as `useActionToast().failure` plus a muted `StaleContentNotice` ("Couldn't update — showing the previous
results", with Retry) beside the content — a notice, never a second alert. Wired on `/champions`, the tier list,
`/champions/[slug]` (and its player-scoped mirror, which shares `useChampion`), `/truemains` and `/matchup`. A
payload is never kept across its **scope** — the champion a page or a recommendation is about — so another
champion's build is never drawn under this one's name; inside it, rows fetched under the previous filters are
kept on purpose, which is the opposite of the admin's same-key `lastGood` (`useOps`, #1426). The leaderboard
composable opts in per consumer (`refetchFailureTitle`): the champion page's Truemains card does not, since its
"refetch" is another champion. The dev mock has a knob for it: `NUXT_DEV_MOCK_FAIL=<regex>` fails every mocked
request whose `path?query` (plus a POST body) matches.

**Both apps now have an `error.vue`, and both render inside their own chrome.** Web's replaced a hand-rolled
centred panel that sat outside `AppHeader` / `AppFooter` — it told a visitor they had left the site. The
portal had **no** `error.vue` at all and fell through to Nuxt's stock page, with no sidebar and no way back;
it now renders inside `NuxtLayout`, so the nav and the ⌘K palette stay up. (`UError` needs `w-full` there:
`UDashboardGroup` is a flex row, so the `<main>` shrinks to its content and its `items-center` then centres
inside that narrow box.)

**The two apps keep opposite copy rules, and that is the point.** The public site derives *everything* from
the status code — `describeHttpStatus`, the same line the inline alerts read — because a raw `statusMessage`
carries the request path on a 404 and the proxied backend's detail on a 5xx. The portal shows the real
reason: the ProblemDetails `detail` and the traceId, because an operator is expected to quote them. Each app
therefore has its own `FetchErrorAlert` with the same name and shape and a different message source.

**A bug the uniformisation exposed:** `error.vue` is handed a NuxtError that has crossed the SSR payload — a
*plain object*, so `instanceof Error` is false and `fetchErrorStatus` read no status off it. Every error
page, 404 included, printed the connectivity line ("Could not reach the server"). `describeHttpStatus` is
split out for callers that already hold the number; it is pinned by a test.

**The inline alert carries the retry (#2723).** A failure state that only says "failed" left the reader editing the URL. `FetchErrorAlert` takes `on-retry` (a Retry button) and `actions` (undo the likely cause — remove the pinned opponent), on the alert itself: still one surface per failure, never a toast or a second notice. An outage never falls through to an empty state either (#1669: an empty state is a correct answer, an error is not), and the error page offers the next step for its case — the unknown champion gets the search, close slugs and `/champions`.

**The `/champions` list's alert retries too (2026-12-14, #2721).** "Failed to load the champion list" re-runs the fetches that failed (`refreshFailed`, `utils/async-data.ts`), once per click. It never retries on its own: the API's cache backs off a failed compute for about 30 s and answers the same error meanwhile, so a loop would only repeat it.

**What is deliberately *not* `FetchErrorAlert`:** the portal's domain-state alerts — "PUUID invalidated",
"Rejected", a seed request's stored error. Those report a *record's* state, not a failed request, and stay
plain `UAlert`s. `color="error"` is not by itself the mark of a fetch failure.

## Empty states go through `UEmpty`, themed like the cards (2026-09-22)

**Decided in #1669, the empty-state half of the vocabulary #1661 settled for errors.** The two are deliberately
separate: an empty state is **not** an error — "no ranked games on this champion yet" is a correct answer, not
a failure, and the codebase already relied on that distinction (`useChampion` swallows a 404 into
`notEnoughData` rather than raising it). #1661 therefore left these alone; this entry finishes the job.

There were twelve hand-rolled empty-state *cards* and no component behind any of them — three paddings
(`px-6 py-12`, `px-6 py-8`, `px-4 py-8`), three card shapes (`surface rounded-lg`, `surface rounded-md`, a
dashed `rounded-xl border-accented bg-muted`) and four title styles (`text-base font-semibold`,
`font-medium`, `text-sm font-medium`, none at all). Nuxt UI ships `UEmpty` — `icon` / `avatar` / `title` /
`description` / `actions` / `variant` / `size` / `loading` — which covers every one of them.

- **Themed once in `app.config.ts`, like `card`**, and for the same reason: the next empty state should
  inherit the shape rather than copy classes a thirteenth time.
- **`soft` is the default and had to be restated opaque.** Nuxt UI's stock `soft` is `bg-elevated/50`, and a
  plain utility out-cascades `@utility surface`'s background — the exact trap the `card` theme already
  documents. Left alone, every empty state would render at 50 % against the translucency #1060 removed.
  `description` also drops Nuxt UI's `text-toned` for the site's own muted/highlighted split.
- **`UEmpty`'s `title` renders an `<h2>`.** That is right where the empty state *is* the page's content
  (a not-found profile, an empty favorites list), and wrong inside a `SectionCard`, whose own title is an
  `<h3>` — the prop would invert the outline. Those call sites (`FallbackBuild`, the matchup recommendation
  card) put both lines in `#description` with the first one emphasised, which is what their markup did
  anyway. The matchup **draft placeholder** takes the same route for a different reason already on record:
  it is deliberately unlabelled by a heading so it reads as a placeholder and not as a third panel.
- **The icon is neutral everywhere now.** It was `text-primary` on favorites and `text-dimmed` on the draft
  stage. An empty-state icon is decorative, and the accent is scarce by rule — so it goes to the component's
  neutral avatar in both.

**"Player not found" stays an empty state, not the 404 page.** A Riot ID can name a real player we simply do
not track: that is "we don't hold this", not "this does not exist". The page keeps its breadcrumb and its
shareable URL, and the card offers a way onward (`actions`) where `error.vue` offers only a way back. The
argument for the 404 page — `champion-route.ts` 404s a URL that names nothing — does not transfer: the
profile fetch is client-only by rule (#862, per-viewer payloads never reach SSR HTML), so the server has
already answered **200** with skeletons and `showError` could not change the status anyway. It would have
bought a different presentation, not a real 404.

**The second pass finished the one-line states in #1681** — eighteen of them, half again as many as the
inventory in #1669 had found (it grepped for "No … yet" and missed `MainsComparison`'s four). They were a bare
`<p class="text-muted">` inside a card; they are `UEmpty` now, description-only and icon-bearing.

- **`size` had to be taught to change the box, not just the type.** Nuxt UI's sizes scale the avatar and the
  font and leave the root at `p-4 sm:p-6 lg:p-8`, so a "small" empty state was still a full-height block and
  converting a `py-3` line grew it threefold. `sm` and `xs` carry their own root padding in the theme, which
  is what makes one usable inside a card body (`sm`) or a compact list (`xs`, no icon — an icon chip in a
  favorite card is taller than the three match rows it replaces).
- **All description-only.** These sit inside a `SectionCard`, so `UEmpty`'s `<h2>` title is either an
  inversion (level 3) or a flat duplicate (level 2); the two that had a bolded pseudo-title keep it as an
  emphasised first line in `#description`, the same shape `FallbackBuild` uses.

**Three failures had been hiding among them, and #1661 missed all three** — `Couldn't load synergies` /
`matchups` / `the comparison`, each hand-written as the same muted line as the empty states around it, with
copy of its own that never saw the real status. The #1661 sweep keyed on `UAlert` and `describeFetchError`
call sites, and these were neither. They are `FetchErrorAlert`s now. The lesson for the next vocabulary sweep:
grep the *copy* as well as the components, because the drift that matters is the state rendered with no
component at all.

## Keycap surfaces and one translucent bar; the type stays Inter (2026-09-27)

**Decided by the product owner in #1709, amending one point of #1060.**
The components borrow the Raycast site's material language — not its look: the rose-gold accent, the `ink`
surfaces and the eclipse hero all stay, and Raycast's animated banded backdrop was mocked up and dropped.

- **Surfaces get a keycap edge** (`--shadow-key`: inset lit top, inset shaded bottom), on every `surface` and on
  filled buttons. It gives a card and a control a physical edge without an outer shadow muddying the four-step
  opaque ladder, which is untouched.
- **Translucency returns for the header bar only** (`glass-bar`). #1060 removed `glass` because translucency
  *everywhere* meant nothing was ever on top of anything. A floating header is the one surface content really
  scrolls behind, so the argument does not apply to it — and it applies to every other surface as much as
  before: `glass-bar` is not a panel material.
- **Typography stays Inter, set tight, and eyebrows stay rose gold.** The pass first moved eyebrows to Geist Mono
  uppercase in `text-dimmed` and set headings lighter (medium) with default tracking. The product owner withdrew
  both after seeing them: the mono label read as a foreign typeface and the loose headings lost the site's voice.
  Five alternatives (Geist, Space Grotesk, Sora, Bricolage Grotesque, an Instrument Serif accent word) were
  compared and rejected in favour of the previous setting. Mono stays where it *is* the meaning — the footer's
  build stamp, tier letters.
- **Primary buttons stay rose gold.** Raycast's CTAs are neutral light-grey; adopting that would remove the
  accent from the one place it means "act here". Only the keycap edge is borrowed.



## Nuxt UI only feeds Tailwind the themes of the components the site uses (2026-10-04)

**Decision:** `ui.experimental.componentDetection` is enabled in `web/nuxt.config.ts` — #1641.

- **Why.** By default Nuxt UI adds the theme file of every component it ships (`@source "./ui"`) to Tailwind's
  sources, so every utility mentioned by a component the site never renders (pricing tables, dashboards, color
  pickers…) ships in the entry stylesheet that every page downloads. Detection scans the layers' `app/`
  directories (the site's and `web/layers/common`'s) for `U*` names and keeps only those themes and their
  dependencies: 39 components today.
- **The saving, measured** (production `nuxt build`, entry stylesheet, zlib gzip -9 / brotli q11):
  301,332 → 216,513 B raw (−28 %), 38,944 → 29,514 B gzip (−9.4 KB, −24 %), 30,665 → 23,537 B brotli
  (−23 %). 763 of 2,563 class selectors disappear, none added. The prose share (#1624) is untouched: with
  `prose` on, the whole `ui/prose` directory stays a source, and the `Prose*` components the pages use only
  depend on `ULink`/`UIcon`, both detected.
- **No visual change, checked three ways** (dev server, `NUXT_DEV_MOCK_API=1`): (1) every class token in the SSR
  HTML of 13 pages (home, champions, tier list, champion, matchup, truemains, player, player-champion, about,
  download, privacy, terms, favorites) still has its rule — zero tokens lost to the removed selectors; (2) a
  computed-style fingerprint of every element after hydration, off vs on, on the main pages plus the open ⌘K
  palette — the only differences were reload noise of the same size as an off-vs-off run (sub-pixel grid
  tracks, a hover transition, inherited text properties on `<img>`, Chrome's serialisation of `calc(infinity * 1px)` on `rounded-full`, whose rule
  is byte-identical in both builds); (3) screenshots of the champion and player pages. A true pixel diff
  was not possible on this machine (no headless Chromium; Firefox headless hung), hence the style diff.
- **The one blind spot.** Detection is a text scan, so a Nuxt UI component picked at runtime from a string
  (`resolveComponent('UModal')`, `:is="'UModal'"`) is not seen and would render unstyled. None exists
  today; if one is added, pass an array instead of `true` (`componentDetection: ['Modal']`) to force it in.
  New components written in templates or scripts are picked up by the next build (and by HMR in dev).

## The two families are committed to the repo, every subset of them, and no build fetches a font (2026-10-06)

**Inter and Geist Mono are served from files in `web/layers/common/public/fonts/`, resolved by a
repo-local @nuxt/fonts provider (`web/layers/common/fonts.ts`); every remote font provider is off, in the
site and the desktop app alike — #1106.**

- **Why.** @nuxt/fonts' Google provider downloaded the faces at build time from the hashed
  `fonts.gstatic.com` URLs Google's CSS API hands out, and those rotate: a cold build (the Docker image,
  which never has a warm font cache) failed once on a 404 with no code change to blame, and the same failure
  on a release build blocks a deploy.
- **All subsets, not latin + latin-ext.** The product owner's call on #1106 was to vendor latin + latin-ext
  and keep the other subsets on the Google CDN as a fallback, so non-latin Riot IDs do not regress. The
  cost that made a split look necessary was 60 static files; Google's *variable* cut is one file per subset
  for every weight, so all of it is 12 files, ~280 kB (latin + latin-ext alone: ~170 kB). Vendoring it all
  keeps the owner's two goals — a hermetic build, no regression for Cyrillic / Greek / Vietnamese names —
  without the CDN half, which would have needed `fonts.gstatic.com` in the production CSP (`font-src 'self'
  data:`) and the desktop app's, and would have sent every visitor's IP to Google from a site whose privacy
  page says it hosts everything on its own infrastructure. Korean and CJK names were never in either family and still use the system font.
- **What the module still does.** The provider only hands it `@font-face` data, so @nuxt/fonts keeps
  generating the size-adjusted fallback faces and injecting them into `--font-sans` / `--font-mono`.
- **Share cards.** Satori reads neither WOFF2 nor variable fonts, so nuxt-og-image used to download static
  Inter cuts at build time too. The cards now render with three committed static Inter WOFF files
  (`web/public/fonts/og/`, 400/600/700, from @fontsource/inter), handed to the module by replacing its
  `#og-image/fonts` list in `web/nuxt.config.ts`; that also retires the #1335 build-order workaround.
- **Licence.** Both families are SIL Open Font License 1.1, which permits bundling and redistribution;
  the licence texts ship beside the files.
- **Updating a family** means replacing the files by hand (fetch Google's CSS with a modern user agent for
  the variable WOFF2 per subset); nothing refreshes them on its own, which is the point.
- **The admin reads the same files (2026-12-09, #2731).** The portal had been left on the system font. It
  now loads `web/layers/common/fonts.ts` in its own `nuxt.config.ts` (the same provider config, every
  remote provider off) and serves `web/layers/common/public/fonts/` at `/fonts` through
  `nitro.publicAssets`; `admin/Dockerfile` copies both from its second build context, as it does the nitro
  layer. One copy of the files, no extra layer: the admin reads the site's tree the way it already reads
  `web/layers/nitro` and `web/shared` (2026-10-19 sharing decision), not by duplicating it.

## The UI refresh: every page in the dashboard's language, Nuxt UI only (2026-10-07)

**Decided by the product owner, page by page on a before/after mock (#1983).** The desktop dashboard
read as modern and the other pages of both apps did not. Option A was chosen over a redesign: keep the identity
(rose gold on ink, Inter, the logo) and every page's structure, and carry the dashboard's language over.

> ⚠️ **`surface` is an opaque, raised step since 2026-12-27** (#2966, top entry); the KPI tiles keep the material below.

- **`surface` is the dashboard KPI tile's material, exactly** — `bg-ink-950/55 ring-1 ring-white/5
  backdrop-blur-md` (the hairline as a border so boxes keep their size). This revisits #1060's "`surface` replaces
  `glass`": the opaque grey read as flat next to the dashboard. The blur only shows where something moves behind
  a pane, so on a flat route a card reads as a dark pane with a hairline — accepted after seeing it. The `UCard`,
  `UEmpty` and `UTable` themes name the fill as `--ui-bg-surface`.
  **Revised 2026-10-19 (#2129): the blur is an opt-in, `surface-blur`.** A Firefox profile of a truemain's profile
  put the GPU at 460–670 ms/s while scrolling its history, one backdrop blur per match row over a flat ground where
  it paints exactly what the fill alone does. `surface` keeps the fill and the hairline; `surface-blur` goes only on
  the panes something moves behind — the home page's tier list and truemains panels on the star field, the app's
  loading board on champion art. The KPI tiles and the champion banner's chips carry their own `backdrop-blur-md`.
- **Stars under the home page only.** The eclipse stays in the hero; `AppBackdrop variant="stars"` runs its star
  field — no orb, corona or reading shield — under the rest of the home page, so its translucent cards have
  something to blur. Every other route stays flat: tried and declined. Even luminance keeps "the eclipse is scoped
  to the home hero" intact: no glow passes behind a table.
- **Nuxt UI components only, themed in `app.config.ts`; no hand-rolled controls, no decorative accent bars** (a
  rose-gold stripe on a card or row was rejected). Colour goes on the data — the win rate, the tier letter. On the
  champion directory the pick and ban rates lose their tint; only the win rate keeps its scale.
- **Detail pages open on a splash banner** (`PageHero` + `KpiTile`, from the dashboard). The champion page: the
  champion's splash, tier, and win/pick/ban rate against the previous patch plus games; the patch left the sample
  line under the name (filters show it), reversing #1498's placement. The tier list keeps its page as it was — a
  banner there was declined. One champion banner (`ChampionHero`) on the champion page and the app's champion page, and
  one tier mark (`TierBadge`, `stacked` over art) on every surface of both apps (#2026). The player-scoped champion
  page drew that banner too until #2043 (2026-10-13): it now opens on the player's banner (`PagePlayerProfile`) on
  the champion's splash, since a main's link must land on a page that reads as the profile it came from; the
  champion is the main column's heading.
- **One rank emblem, one rank label** (2026-10-13, #2025). A row that cannot write the rank draws `RankEmblem`:
  the crest at 24 px, the division beside it below the apex (`text-xs`), the profile card's `RankSummary` on hover
  — the truemains table, the champion page's rows, the home teaser, the app's build mains and the match scoreboard
  (crest only, 18 px). The table's variant won where the copies had drifted (the home teaser and the champion page
  drew a 26 px crest with a `text-sm` division). Every rank written out goes through `formatRank` /
  `formatTierName` / `formatLeaguePoints` (`web/shared/utils/ranks.ts`): **title case**, the way the client prints it —
  `Diamond II · 1,204 LP`, `Master` with no division at the apex — on the pages, the tooltips, the crest's own
  title and the share card; the capitals `DIAMOND II` of the old `formatTier` are gone. The truemains table and the
  champion page's rows share their columns (`LeaderboardLanes`, `LeaderboardChampions`, `LeaderboardScore`,
  `RankEmblem`, `OtpBadge`) and their derived values (`utils/leaderboard-row.ts`) (#2028); the one OTP pill is the
  table's (`py-px`, `leading-none`), the profile's main champions included.
  **Confirmed 2026-12-14 (#2721 call 8, option a):** apex rows keep the crest alone, the LP stays in the hover card;
  printing the LP where the division would be was proposed (#2726) and declined.
- **One profile page for both apps** (`page/PlayerProfile.vue`): the site's `/truemains/{nameTag}` and its
  player-scoped champion pages (#2043), the app's dashboard and the app's own profile route (other players open in
  the app, no longer on the site). Banner on the champion the player truemains (the client's chosen skin on the
  dashboard: Riot's API does not serve it); four form
  tiles — KDA, kill participation, CS/min, deaths; damage, gold and vision were dropped since the list endpoint does
  not serve them; comparing to the player's elo was tried and set aside, sparklines kept; the dashboard's match row;
  and the activity grid on both apps (the app folds it from its own games, without a patch window).
- **One match detail** (`MatchDetailPanel`): full-width tabs Overview / Timeline / Build / Runes. The timeline's
  turning points are read on the curve — the hovered minute's events in the tooltip — never as a list under it.
  Build keeps the site's skill-order grid; Runes shows all ten players. The app's own copies were removed.
- **A qualifier is a dot, not a triangle** (2026-10-13). The thin-sample caveat on the champion banner and the
  player's champion heading, the retired count on a profile main, the builder's thin-sample and standard-build
  fallback notes all drew `i-lucide-triangle-alert` in the warning colour — louder than the number it qualified,
  and repeated on every one of those surfaces. They now share `WarningDot`: a 6 px dot in `bg-warning`, an idle-status mark, the
  explanation in its tooltip, cut to the fact itself (`Only 14 games on record`, `Last measured on 1 Aug, games
  since aged out`) — the advisory tails ("treat it as a rough signal…") are gone. The triangle stays where it
  heads a message of its own: alerts, toasts, error pages.
- **On a phone, a row keeps what the page is read for** (2026-12-10, #2725). The UI audit of 2026-12-07 found
  shared rows keeping their desktop shape at 390 px: the banner's share actions left a Riot ID one letter wide, the
  champion page stacked four lines of controls before the champion's name, the scoreboard cut ten names to a letter.
  Under `sm`, `PageHero`'s actions take their own line under the identity (Copy link icon-only), and the profile's
  Riot ID wraps, at the tag first, rather than truncate — a shared profile has to say whose it is. The champion
  page's row keeps the lanes and the rank and folds patch, population and opponent into a **Filters** `UDrawer`
  whose trigger names a pinned opponent (`Filters · vs Fiora`), so a matchup scope is never hidden. The directory
  and tier list rows fill the width line by line; from `md` they are the same single row the directory decision
  requires. The scoreboard line sizes off its own width (`@container`, as the match row since #967), giving the
  name a 5.5rem floor and bringing spells and runes, CS and KP, damage, then items back as it widens — the games
  drawer and the app's narrow window get the same tiers. Page rows from `sm` up are unchanged; a scoreboard
  narrower than 40rem drops its items column rather than the names.
- **One focus ring** (2026-12-10, #2752). The UI audit of 2026-12-07 found two focus styles side by side — the
  hand-drawn `ring-2 ring-primary` and Nuxt UI's own 3px outline at 25 % of the control's colour — and several
  under 3:1 against the page: that halo on every ghost and neutral control, `ring-primary/60` on the KPI tiles,
  `ring-warning/40` on `WarningDot`, rows on `surface-hover` whose focus only raised the fill. Hand-drawn controls
  now take `focus-ring` (a solid 2px `--ui-primary` outline, 2px out; `focus-ring-inset` 2px in for a row flush
  with a card or clipped by `overflow-hidden`; `focus-ring-within` for a box whose focused child is hidden, the
  position strip's radios), and `surface-hover` draws it on focus by itself. An outline, never `ring-*`: it
  keeps the box-shadow slot `keycap` and the inset rings share, and it survives forced-colors mode. Nuxt UI's
  halo is not restyled component by component: one unlayered `[data-slot]:focus-visible { outline-color:
  var(--ui-primary) }` in `theme.css` outranks every layered utility and makes it solid rose gold, on the site and
  the desktop app alike. It only colours an outline something already draws, and only on Nuxt UI's parts: the draft
  card keeps its neutral white focus, which must not read as the player's ring. The admin keeps Nuxt UI's stock focus.
- **A small control's tap area grows on touch, not its drawing** (2026-12-14, #2725). The audit measured the
  controls a phone page depends on at 24–30 px: the position strip (30 px on `/matchup` at every width), the
  favourite star (28 px), the header's search and menu buttons (32 px). They take `touch-target` (`theme.css`):
  on a coarse pointer a transparent `::after` widens the hit area to 44 × 44 px around the control, which keeps
  the size it draws, and a mouse keeps the drawn box. Abutting controls must not grow over each other, so the
  position strip draws each lane 44 px wide on touch (`pointer-coarse:min-w-11`) and grows only its height, and
  the header spaces its two buttons on touch. The matchup spread's icons are not touch targets of this kind:
  their positions are the data, and a first tap only selects one (#2354).

---
name: TrueMain
description: League of Legends champion statistics from the players who main the champion — dark, dense, rose gold on ink.
colors:
  rosegold-300: "#eeaea3"
  rosegold-400: "#e58f83"
  rosegold-500: "#d9736c"
  rosegold-700: "#a1454a"
  rosegold-950: "#3c191d"
  gold: "#d9b676"
  ink-50: "#f7f7f8"
  ink-200: "#d9d9dd"
  ink-400: "#8b8b95"
  ink-500: "#6a6a74"
  ink-700: "#3a3a42"
  ink-800: "#26262c"
  ink-900: "#17171b"
  ink-950: "#0b0b0d"
  bg-page: "#0b0b0d"
  bg-muted: "#131317"
  bg-elevated: "#1b1b20"
  bg-accented: "#24242a"
  border-default: "#26262c"
  border-accented: "#3a3a42"
  text-highlighted: "#ffffff"
  text-default: "#d9d9dd"
  text-muted: "#8b8b95"
  text-dimmed: "#82828c"
  data-good: "#e58f83"
  data-good-dim: "#b88d8c"
  data-mid: "#8b8b95"
  data-bad-dim: "#7b7b85"
  data-bad: "#6a6a74"
  tier-s: "#f9d457"
  tier-a: "#e2b95c"
  tier-b: "#b9c2cd"
  tier-c: "#b3763f"
  tier-d: "#837a7c"
  result-win: "#38bdf8"
  result-loss: "#f87171"
  ally: "#4f8fff"
  enemy: "#ff4d5e"
typography:
  display:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "3rem"
    fontWeight: 600
    lineHeight: 1.1
    letterSpacing: "-0.025em"
  headline:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1.875rem"
    fontWeight: 600
    lineHeight: 1.2
    letterSpacing: "-0.025em"
  title:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 500
    lineHeight: 1.43
  body:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 400
    lineHeight: 1.625
  caption:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.75rem"
    fontWeight: 400
    lineHeight: 1.33
  stat-value:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontWeight: 600
    letterSpacing: "-0.02em"
    fontFeature: "tnum"
  stat-label:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "11px"
    fontWeight: 500
    lineHeight: 1.2
    letterSpacing: "0.12em"
  tier-letter:
    fontFamily: "Geist Mono, ui-monospace, monospace"
    fontWeight: 700
    letterSpacing: "-0.025em"
rounded:
  sm: "4px"
  md: "6px"
  lg: "8px"
  xl: "12px"
  2xl: "16px"
  full: "9999px"
spacing:
  card-sm: "12px"
  card: "16px"
  page-gutter: "16px"
  page-gutter-md: "24px"
  section: "24px"
  prose-block: "16px"
  prose-section: "32px"
components:
  card:
    backgroundColor: "rgb(11 11 13 / 0.55)"
    rounded: "{rounded.2xl}"
    padding: "12px (16px from sm)"
  table:
    backgroundColor: "rgb(11 11 13 / 0.55)"
    rounded: "{rounded.xl}"
    height: "48px rows"
  table-header-cell:
    typography: "{typography.stat-label}"
    textColor: "{colors.text-dimmed}"
  button-primary:
    backgroundColor: "{colors.rosegold-400}"
    textColor: "{colors.ink-900}"
    rounded: "{rounded.md}"
  button-neutral-subtle:
    backgroundColor: "{colors.bg-elevated}"
    textColor: "{colors.text-default}"
    rounded: "{rounded.md}"
  badge-subtle:
    backgroundColor: "rgb(229 143 131 / 0.1)"
    textColor: "{colors.rosegold-400}"
    rounded: "{rounded.md}"
  skeleton:
    backgroundColor: "{colors.ink-700}"
  empty-state:
    backgroundColor: "rgb(11 11 13 / 0.55)"
    rounded: "{rounded.lg}"
  warning-dot:
    size: "6px"
    rounded: "{rounded.full}"
  header-bar:
    rounded: "{rounded.2xl}"
    width: "max 72rem"
---

# Design System: TrueMain

<!--
Scan-mode `/impeccable document` of the incumbent system, 2026-12-07. Sources: `web/layers/common/app/assets/css/theme.css`
(tokens, normative), `web/layers/common/app/app.config.ts` (Nuxt UI theme), `web/app/assets/css/main.css` (page transitions),
`web/layers/common/fonts.ts`, `web/docs/DESIGN_SYSTEM.md`, `.claude/docs/decisions/design-system.md`, and computed styles sampled on
preprod. The qualitative language (North Star, colour names) was not confirmed in an interview: it is drawn from the code comments
and decision log and is to be validated by the product owner. This file covers the public site and the shared layer the desktop app
renders; the operator portal has its own `admin/DESIGN.md`. If this file and `theme.css` ever disagree, `theme.css` wins and this
file is stale.
-->

## Overview

**Creative North Star: "Rose gold on ink"** *(working name, to be confirmed by the product owner)*

A dense, dark data instrument. The page is near-black, faintly cool charcoal (`ink`); every panel is a dark pane with a white hairline;
and a single warm accent, rose gold, is spent scarcely — on the brand, on interaction, and on the good end of a measurement. The
system's own phrase is that the colour goes **on the data**: a win rate above average is rose gold, an average one is grey, a losing
one is simply not highlighted. Depth comes from four opaque background steps and a keycap edge, not from glow or shadow.

The density is that of a stats tool read between games: 14 px body, 11 px uppercase micro-labels, 48 px table rows, tabular figures
everywhere. Expression lives in a few precise places — the WebGL eclipse inside the home hero, champion splash art behind detail
banners, the medal-coloured tier letter, the gold crown of an MVP game — and nowhere else. The product owner has explicitly withdrawn
glassmorphism, a second "bad" hue, a monospaced stat face, eyebrows and slogans on the home page and `/download` (inner pages keep their eyebrow), the home star field, accent bars on
cards and any light theme.

**Key Characteristics:**
- Dark-only: tokens sit on `:root`, no `dark:` variant, no colour-mode toggle.
- One accent (rose gold) with one rarer metal (gold) above it; everything else is the `ink` ramp.
- A one-sided data axis: good is rose gold, average and bad step down the neutral ramp.
- Nuxt UI v4 components themed once in `app.config.ts`; no hand-rolled controls.
- Inter for everything read, Geist Mono only where monospace is the meaning (tier letters, an empty-slot glyph, hex codes).
- Riot's own vocabularies (rank colours, rune trees, stat colours) are reproduced as vocabularies, never as scales.

## Colors

A cool near-black neutral ramp carrying one scarce warm accent, with Riot's in-game vocabularies quarantined to prose.

### Primary
- **Rose Gold** (`rosegold-400`): the Nuxt UI `primary`. Logo, active navigation, focus rings, primary buttons, links, selected
  states, the `S` tier, and `data-good` — the above-average end of every measurement. Because it also means "good number", it never
  signals affordance on its own.
- **Rose Gold ramp** (`rosegold-50` … `rosegold-950`, full ramp in `theme.css`): hover/active shades through Nuxt UI, the activity
  grid's four-step presence ramp, the logo gradient.

### Secondary
- **Metal Gold** (`gold`): the accent-of-the-accent. Hairlines, the logo sheen, the MVP crown, and the *standout* step above
  `data-good` (a Perfect KDA, a 75+ performance score). Text and small marks only — never a fill.

### Tertiary
- **Medal ladder** (`tier-s` bright gold, `tier-a` gold, `tier-b` silver, `tier-c` bronze, `tier-d` iron): the champion tier S→D, on
  `TierBadge` only. Five ranks that read as ranks without a legend. No step is rose gold: in a table that also carries a win rate,
  rose gold keeps its one meaning, above average (#2721).
- **Result colours** (`result-win` sky, `result-loss` red — `--color-result-*` in `theme.css`, read through
  `web/layers/common/app/utils/result-tone.ts`): which side won a game — the match row's wash and Victory/Defeat label (its 3 px
  edge mark only on a row too narrow for the label), match-detail team headers, the matchup spread's red-to-blue wash. The one
  named exception to the one-hue data axis: a result, not a measurement, so a good or bad stat still reads on the data axis.
- **Ally / Enemy** (`ally` blue, `enemy` red): the client's "blue is us, red is them" — draft, overlay and the win-probability curve.
  Tints and hairlines only, never a fill behind text.

### Neutral
- **Ink ramp** (`ink-50` … `ink-950`): the Nuxt UI `neutral`. Text, borders, skeletons, and the bottom of the data axis.
- **Page Black** (`bg-page`, `ink-950`): the document fill.
- **Recessed** (`bg-muted`): inset strips, wells, the search field.
- **Raised** (`bg-elevated`): rows and raised blocks.
- **Interactive** (`bg-accented`): hover and nested states (`surface-hover`, selectable table rows).
- **Pane** (the `surface` fill, `ink-950` at 55 %): every card, table and empty state — the desktop dashboard tile's pane without its
  blur. Over the page it reads as a slightly lifted dark card with a 5 % white hairline.
- **Text** (`text-highlighted` white, `text-default` ink-200, `text-muted` ink-400, `text-dimmed` `#82828c`): the four semantic
  text tokens cover every text colour need. `dimmed` is lifted off ink-500 so it clears WCAG AA on the page, recessed and raised
  surfaces (#2719).

### Riot vocabularies (prose only)
- **Ranked tiers** (`--color-rank-*`, Iron → Challenger): Riot's rank colours, because a player reads Gold from the colour before the
  word. Text, the LP chart and share cards.
- **Rune trees** (`--color-rune-*`) and **stat colours** (`--color-stat-*`): text emphasis inside tooltip and build-summary prose
  only — never `bg-*`, `ring-*`, `border-*`, never on a measurement.

### Named Rules
**The Colour-on-the-Data Rule.** Rose gold marks what is above average; nothing below average gets a second hue. A losing figure is
grey, not red: below-average *text* is `text-dimmed`, the two `data-bad` greys are for fills (`MetricBar`), where 3:1 is the bar
and their text contrast would fail AA (#2721). A rate is toned from the percent it prints, so two cells printed "53%" share a tint and
a figure printed "50%" is never coloured (#2724). (Decision: `.claude/docs/decisions/design-system.md`, #1096.)

**The Result Colours Exception.** Which side won a game, and only that, reads in two hues, `result-win` and `result-loss` (see
Tertiary). It is the one place blue and red mean good and bad for the reader, kept on purpose so a match row and the matchup spread
agree; it never extends to a stat (#2721).

**The Scarce Accent Rule.** Rose gold is never a generic surface tint and never a decorative stripe: no accent bars on cards or rows.

**The Vocabulary Quarantine Rule.** Riot's stat, rune and rank colours are words in a sentence, not a scale; a reader must never wonder
whether cyan means "magic resist" or "good".

## Typography

**Display Font:** Inter (vendored variable WOFF2, every subset, `web/layers/common/fonts.ts`)
**Body Font:** Inter
**Label/Mono Font:** Geist Mono — tier letters, the builder's empty-slot glyph, hex codes only

**Character:** One family, set tight. Hierarchy comes from size, weight, case and tracking — never from a second typeface (a mono stat
face was tried in #1060 and withdrawn in #1111).

### Hierarchy
- **Display** (600, 2.25rem → 3rem from `sm`, line-height 1.1, `tracking-tight`): the home hero headline only.
- **Headline** (600, 1.5rem → 1.875rem from `sm`, `tracking-tight`): page titles through `PageHeader`, the home section title.
- **Eyebrow** (Inter 500, 0.875rem, sentence case, rose gold — the `eyebrow` utility): the short label above a page title in `PageHeader` (e.g. "Meta" on the tier list). Every inner page carries one; the home page (#2552) and `/download` (#2707) are the exceptions (#2721).
- **Title** (500, 0.875rem, `text-highlighted`): `SectionCard` and card titles — small and bright, not large.
- **Panel heading** (600, 0.875rem, sentence case, `text-highlighted`): a home panel's title ("Top of the tier list", "Top truemains"), never uppercase tracked capitals, which is an eyebrow's shape (#2721).
- **Body** (400, 0.875rem, `text-muted`): table cells, descriptions.
- **Long-form body** (400, 1rem, line-height 1.75, `text-muted`, a measure of about 68 characters, `33em`; h2 1.25rem, h3 1.125rem, 600, `text-highlighted`): the prose pages (`ui.prose`: `/about`, `/privacy`, `/terms`, #2721).
- **Caption** (400, 0.75rem, `text-muted`): sub-lines, sample counts, card captions.
- **Stat value** (600, tabular figures, −0.02em, `text-highlighted`, size chosen by the call site): every measurement.
- **Stat label** (500, 11 px (`text-2xs`, the floor for functional text), uppercase, 0.12em, `text-dimmed`): the label of a stat pair and every table header.
- **Tier letter** (Geist Mono 700): `TierBadge`.

### Named Rules
**The Stat Pair Rule.** A measurement is a value and its label, and the gap between them is the point: a 600-weight tabular value
over an 11 px uppercase dimmed label — never `text-sm` over `text-xs` in the same weight.

**The One Family Rule.** Inter carries everything the reader reads. Monospace is a meaning, not a flourish.

**The Eyebrow Rule.** An inner page opens on a rose eyebrow over its title (`PageHeader`). The home page and `/download` carry none,
and their section and panel titles are plain sentence-case headings. (Decision: `.claude/docs/decisions/design-system.md`, #2721.)

## Layout

- **Container**: content sits in `mx-auto max-w-6xl` (72 rem) with `p-4` / `md:p-6` gutters; the floating header uses the same width.
  The champion page runs two columns at `xl`; profiles use a main column plus an 18 rem card rail (21 rem on the player-scoped
  champion page).
- **Rhythm**: `space-y-6` between blocks of a page, `space-y-8` between prose sections, a 16 px prose rhythm, card padding 12 px
  (16 px from `sm`).
- **Container queries over breakpoints for reused rows**: tables, `MatchRow` and the directory are `@container`s that drop columns
  as they narrow (a match row reads from 320 px), so one component reads right full-width, in a drawer and on a phone.
- **Shell**: `AppSkipLink`, a sticky floating header (`glass-bar`, rounded 16 px, 2 px rose-gold loading bar on its bottom edge), one
  `UMain`, `AppFooter` with the Riot disclaimer and the build stamp.
- **Motion**: page content fades in over 180 ms with a 6 px rise once the destination has resolved; the old page leaves at once; none on
  query-only navigations or under reduced motion. Skeleton pulses run eight 2 s cycles and stop; under reduced motion they do not
  run at all and the match row expands without animating its height, while progress spinners keep turning (#2732).

## Elevation & Depth

Tonal layering, not shadow. Four opaque background steps (page → recessed → raised → interactive) carry nesting; the `surface` pane and
its 5 % white hairline carry panels; a keycap edge makes a panel or a filled control read as a key. Translucency is spent once, on the
floating header, the only surface content scrolls behind. A blur on any other pane is an opt-in (`surface-blur`) for the few panes
something moves behind.

### Shadow Vocabulary
- **Keycap edge** (`box-shadow: inset 0 1px 0 0 rgb(255 255 255 / 0.05), inset 0 -1px 0 0 rgb(0 0 0 / 0.2)`): filled buttons
  (`solid`, `soft`, `subtle`) and recessed controls; composes with rings through Tailwind's inset-shadow slot.
- **Header float** (`box-shadow: inset 0 1px 0 0 rgb(255 255 255 / 0.06), 0 8px 32px -8px rgb(0 0 0 / 0.6)`): `glass-bar` only.

### Named Rules
**The Flat Ladder Rule.** Depth is a step on the background ladder. A hover raises a row to the next step (`surface-hover`) rather than
washing it with a tint; never restate `surface`'s fill with a translucent utility (it out-cascades the material).

## Shapes

Softly rounded rectangles. Cards 16 px (`rounded-2xl`), tables 12 px (`rounded-xl`), empty states 8 px (`rounded-lg`), buttons and
badges 6 px (`rounded-md`), avatars a rounded square, portraits and dots circular. Borders are hairlines (5 % white on panes,
`ink-800` on dividers). The tier chip on the tier list is the champion portrait with its lane badged into a corner.

## Components

### Buttons
- **Shape:** gently rounded (6 px).
- **Primary:** rose gold fill, keycap edge; used for the one main action of a region.
- **Neutral:** `color="neutral"` in `subtle`, `soft`, `ghost` or `outline`; the common case for toolbar and filter controls.
- **Hover / Focus:** Nuxt UI's shade step; focus is a primary ring, except on draft cards, whose focus is a neutral white outline.

### Chips / Badges
- **Style:** `UBadge` defaults to `subtle` — a 10 % tint with a 25 % inset ring of the same colour; never a solid pill.
- **OTP pill / verdict:** a gold-tinted pill on `--color-gold` (20 % fill, 50 % ring, gold text) — #2730.

### Cards / Containers
- **Corner Style:** 16 px.
- **Background:** the `surface` pane (`ink-950` 55 %) with a 5 % white hairline, divided sections (`divide-default`).
- **Shadow Strategy:** none at rest (see Elevation).
- **Internal Padding:** 12 px, 16 px from `sm`. `SectionCard` is the house wrapper: title prop (drives `aria-labelledby`), no subtitle
  or method footnote on public pages — definitions go in a hover.

### Tables
- `UTable` in a 12 px `surface`, 48 px rows, `stat-label` headers, header sorting bound to the URL, a selectable row raises to
  `bg-accented` and navigates on `@select`.

### Inputs / Fields
- **Search:** recessed field on `bg-muted` with the keycap edge, opening a lazy `UCommandPalette` (⌘K on the header instance).
- **Filters:** `USelectMenu`, `RolePicker` (icon toggle group), the truemains toggle; one shared filter row on the directory and tier list.

### Navigation
- Floating header: logo, section links, the "Desktop app" link with a Beta badge, the search trigger. Active link in rose gold.

### Signature components
- **TierBadge** — the medal-coloured Geist Mono tier letter; one tier mark everywhere.
- **MatchRow** — 54 px match row, the result as a wash and the Victory/Defeat label; a 3 px edge mark stands in for the label only
  on a row too narrow for the label, one component per column, container-query tiers from 320 px.
- **Account** — `UUser` + rounded-square `UAvatar`, `Name#TAG`, region flag, OTP pill; every player on every surface.
- **WarningDot** — a 6 px warning-coloured dot whose tooltip states a qualifier (thin sample, retired count, fallback); never a
  triangle or a banner.
- **RateBadge / KpiTile / StatBlock** — the stat pair at three scales.
- **PageHero** — splash-art banner of detail pages (champion, profile, player-scoped champion page).
- **Skeletons** — the real component in `pending` mode; blocks are `ink-700` so they still read at the pulse's half opacity.

## Do's and Don'ts

### Do:
- **Do** take every colour from `theme.css` tokens and every component look from `app.config.ts`; extend the theme there, not at the call site.
- **Do** put colour on the measurement (win rate, tier letter), with rose gold for above average and the ink ramp below.
- **Do** pair every figure with its sample, and qualify a thin one with a `WarningDot`.
- **Do** use `text-highlighted` / `text-default` / `text-muted` / `text-dimmed` rather than raw `text-ink-*`.
- **Do** build literal class maps (as `TierBadge.vue` does) instead of interpolated class names Tailwind cannot see.
- **Do** check a token change on `/dev/design-system` before touring the pages, and remember the layer ships in the desktop app.

### Don't:
- **Don't** add a light theme, a `dark:` variant or a colour-mode toggle.
- **Don't** add an accent bar (a rose-gold stripe on the left of a card or row).
- **Don't** introduce a second hue for "bad" (red, amber, teal): the cold→warm axis was withdrawn in #1096.
- **Don't** use glass or blur outside the header; don't restate `surface`'s fill with `bg-elevated/60`-style utilities.
- **Don't** set measurements in Geist Mono, or add eyebrows, a slogan or a CTA band to the home page; no eyebrow on `/download` either.
- **Don't** set a home panel title as uppercase tracked capitals; it is a sentence-case `text-sm font-semibold` heading.
- **Don't** use Riot's stat, rune or rank colours as fills, rings or on measurements.
- **Don't** hand-roll a control Nuxt UI already provides.

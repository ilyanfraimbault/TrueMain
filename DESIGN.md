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
  bg-muted: "#0f0f12"
  bg-surface: "#1c1c21"
  bg-elevated: "#23232a"
  bg-accented: "#2c2c34"
  border-default: "#2c2c34"
  border-accented: "#3a3a42"
  text-highlighted: "#ffffff"
  text-default: "#d9d9dd"
  text-muted: "#a0a0aa"
  text-dimmed: "#8a8a94"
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

<!-- impeccable:design-map -->
Name: TrueMain
Colors: primary rosegold-400 #e58f83 (also data-good); secondary gold #d9b676; neutral ink-950 #0b0b0d; data axis data-good → data-bad, one hue, for meters and curves only (figures are neutral); tier ladder tier-s bright gold → tier-d; result colours result-win / result-loss, the one two-hue exception (all tokens in the front matter)
Fonts: Inter (display, headline, title, body, caption, stat-value, stat-label); Geist Mono (tier-letter)
Spacing: card-sm 12px, card 16px, page-gutter 16px, page-gutter-md 24px, section 24px, prose-block 16px, prose-section 32px
Radius: sm 4px, md 6px, lg 8px, xl 12px, 2xl 16px, full 9999px
North Star: "Rose gold on ink" (working name, to be confirmed by the product owner)
Rules:
- The Neutral Figure Rule. A figure is never coloured, an LP move excepted (result colours): above average is `text-highlighted`, average `text-muted`, below `text-dimmed`. A rate is toned from the percent it prints. Rose gold marks the good end of what is drawn (meters, curves), and nothing below average gets a second hue.
- The Result Colours Exception. Which side won a game, and only that, reads in two hues (`result-win` sky, `result-loss` red): the match row's full-width wash (20 % at most) and Victory/Defeat label, its 3 px edge only on a row too narrow for the label, the match-detail team bands and damage bars, LP moves, the matchup spread's red-to-blue wash. A good or bad stat stays neutral.
- The Scarce Accent Rule. Rose gold is never a generic surface tint and never a decorative stripe: no accent bars on cards or rows.
- The Vocabulary Quarantine Rule. Riot's stat, rune and rank colours are words in a sentence, not a scale; a reader must never wonder whether cyan means "magic resist" or "good".
- The Stat Pair Rule. A measurement is a value and its label, and the gap between them is the point: a 600-weight tabular value over a 12 px dimmed label in sentence case, never `text-sm` over `text-xs` in the same weight.
- The One Family Rule. Inter carries everything the reader reads. Monospace is a meaning, not a flourish.
- The Eyebrow Rule. An inner page opens on a rose eyebrow over its title (`PageHeader`); the home page and `/download` carry none, and their panel titles are sentence-case `text-sm font-semibold` headings.
- The Raised Card Rule. A card (`surface`) is lighter than the page or pane it sits on, and what sits on a card is lighter again. A section inside a card is parted by space and hairlines, not by another `surface`.
- The Section Title Rule. The title of a card or section is `section-title`: 14 px, semibold, white, sentence case, inside the card it names.
- The Ambient Light Rule. Coloured light sits behind the cards, never on them: `ambient-shell` and `ambient-page` in rose gold and gold, `ambient-sides` in the two teams' colours on the draft, `ambient-rank` in one corner of the ranked card. Never violet.
- The Flat Ladder Rule. Depth is a step on the background ladder: a hover raises a row to the next step (`surface-hover`) rather than washing it with a tint.
Elevation:
- Keycap edge: inset 0 1px 0 0 rgb(255 255 255 / 0.05), inset 0 -1px 0 0 rgb(0 0 0 / 0.2)
- Header float: inset 0 1px 0 0 rgb(255 255 255 / 0.06), 0 8px 32px -8px rgb(0 0 0 / 0.6)
Don't:
- Don't add a light theme, a `dark:` variant or a colour-mode toggle.
- Don't add an accent bar (a rose-gold stripe on the left of a card or row).
- Don't introduce a second hue for "bad" (red, amber, teal): a cold→warm axis was tried and withdrawn.
- Don't use glass or blur outside the header; don't restate `surface`'s fill with `bg-elevated/60`-style utilities.
- Don't set measurements in Geist Mono, or add eyebrows, a slogan or a CTA band to the home page; no eyebrow on `/download` either.
- Don't set a title, a label or a table header in uppercase tracked capitals.
- Don't use Riot's stat, rune or rank colours as fills, rings or on measurements.
- Don't hand-roll a control Nuxt UI already provides.
Map: web/layers/common/app/assets/css/theme.css
Map: web/layers/common/app/app.config.ts
Map: web/app/assets/css/main.css
Map: web/layers/common/fonts.ts
Map: web/docs/DESIGN_SYSTEM.md
Map: .claude/docs/decisions/design-system.md
Map: admin/DESIGN.md
Map: web/layers/common/app/utils/result-tone.ts
Full: .impeccable/design-full.md (read a section when you need its detail)

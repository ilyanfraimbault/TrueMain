---
name: TrueMain admin
description: The operator portal of TrueMain — a Nuxt UI dashboard on the site's rosegold/ink foundations.
colors:
  rosegold-400: "#e58f83"
  rosegold-500: "#d9736c"
  ink-200: "#d9d9dd"
  ink-400: "#8b8b95"
  ink-500: "#6a6a74"
  ink-700: "#3a3a42"
  ink-800: "#26262c"
  ink-950: "#0b0b0d"
  bg-page: "#0b0b0d"
  bg-muted: "#131317"
  bg-elevated: "#1b1b20"
  bg-accented: "#24242a"
  border-default: "#26262c"
  text-highlighted: "#ffffff"
  text-default: "#d9d9dd"
  text-muted: "#8b8b95"
  text-dimmed: "#82828c"
  chart-accent-sky: "#38bdf8"
  chart-accent-amber: "#fbbf24"
typography:
  page-title:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1rem"
    fontWeight: 600
  kpi:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1.5rem"
    fontWeight: 600
  body:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 400
  caption:
    fontFamily: "Inter, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.75rem"
    fontWeight: 400
rounded:
  md: "6px"
  lg: "8px"
  full: "9999px"
spacing:
  card-sm: "12px"
  card: "16px"
components:
  card:
    backgroundColor: "{colors.bg-page}"
    rounded: "{rounded.lg}"
    padding: "12px (16px from sm)"
  button-primary:
    backgroundColor: "{colors.rosegold-400}"
    rounded: "{rounded.md}"
  skeleton:
    backgroundColor: "{colors.ink-700}"
  badge:
    variant: "subtle"
  empty:
    variant: "naked"
    size: "sm"
---

# Design System: TrueMain admin

<!--
Scan-mode `/impeccable document`, 2026-12-07, child of the root `DESIGN.md`. Paths below are relative to `admin/`. Sources: `app/app.config.ts`,
`app/assets/css/main.css`, `app/utils/chart-palette.ts`, `app/layouts/default.vue`, and the repository's
.claude/docs/decisions/admin-health-and-charts.md, and computed styles sampled on preprod (8 px outline cards; the system font it measured was replaced by Inter in #2731).
This records the portal as it is, including where it diverges from the site; the divergences are listed under
"Drift from the site" and are not endorsed as rules.
-->

## Overview

**Creative North Star: "The cockpit"** *(working name, to be confirmed by the product owner)*

A stock Nuxt UI dashboard (`UDashboardGroup`, collapsible `UDashboardSidebar`, `UDashboardNavbar` + `UDashboardToolbar`) dressed in
the site's foundations: `rosegold` primary, `ink` neutral, the same four-step dark background ladder (#1409). It is denser and plainer
than the site — mostly `text-xs` and `text-sm`, outline cards, tables and charts — and its expression is limited to the verdict colours
of the health cockpit and the chart palette. Every panel answers in one line, with method notes behind an info popover.

**Key Characteristics:**
- The site's design system itself: `main.css` imports `web/layers/common/app/assets/css/theme.css` (ramps, gold, data axis, tier
  scale, dark ladder, `surface`, `stat-value` / `stat-label`), and the same Inter, read from the site's files (#2731).
- Dark-only, like the site: no colour-mode toggle, the ladder on `:root`, `theme-color` the `ink-950` page colour (#2721).
- Stock Nuxt UI component themes except card padding, the skeleton fill, and three borrowed from the site: badges default to
  `subtle`, empty states are `UEmpty` (`naked`, `sm`, the site's padded sizes) and table headers are the site's micro-labels.
- Status colours (success / warning / error) carry the health vocabulary.

## Colors

### Primary
- **Rose Gold** (`rosegold-400`): Nuxt UI `primary` — the sidebar's shield mark, active navigation, primary buttons, the first chart
  series (`CHART_PRIMARY`, read from the site's generated `THEME_HEX`).

### Secondary
- **Chart Sky** and **Chart Amber**: the second and third members of the categorical chart triad (rosegold → sky → amber), chosen
  because every pair separates under colourblind simulation. Slots 4–6 are a measured downgrade spent on one chart.

### Neutral
- **Ink ladder** (`bg-page` → `bg-muted` → `bg-elevated` → `bg-accented`, `border-default`): the site's own tokens, on `:root`,
  read from its `theme.css`.
- **Text**: the same four semantic text tokens.

### Status
- Nuxt UI defaults (not overridden): `success`, `warning`, `error` drive verdict tiles, badges, the sidebar Health dot, the tab
  favicon and log levels. Green, amber and red are legitimate here — this is a health vocabulary, not the site's data axis.

## Typography

**Body Font:** Inter, the site's face (#2731). `--font-sans` / `--font-mono` (Inter / Geist Mono) come from the site's `theme.css`,
which `main.css` imports, and `nuxt.config.ts` resolves them with the site's vendored @nuxt/fonts provider from the site's committed files
(`web/layers/common/fonts.ts`, `public/fonts/`), every remote provider off. Figures use `tabular-nums` as on the site.

### Hierarchy
- **Page title** (600, 1rem): the `UDashboardNavbar` title.
- **KPI** (600, 1.5rem): stat cards on Overview and Health.
- **Body** (400, 0.875rem): table cells, forms.
- **Caption** (400, 0.75rem, `text-muted` / `text-dimmed`): the one-line panel caption under a `PanelTitle`, table meta. The dominant
  size of the portal.

## Layout

Sidebar + panel dashboard, full width. Four labelled sidebar groups (Monitor, Data, Accounts, System) plus Known players; one navbar per
page with a single refresh button; a toolbar only where there are filters. Panel bodies scroll vertically (a global rule pins their
children's `flex-shrink` so tables keep their height). ⌘K palette (`UDashboardSearch`).

## Elevation & Depth

Flat. Cards are Nuxt UI's stock `outline` variant (page-colour fill, `ink-800` ring); the sidebar is tinted `bg-elevated/25`. No keycap
edge, no `surface` pane, no blur.

## Shapes

Stock Nuxt UI radii: cards 8 px, buttons and inputs 6 px, badges and dots round.

## Components

- **PanelTitle** — every panel header: a title, at most one caption line, an `i-lucide-info` button opening a `UPopover` with the long
  text. Two shapes: `title` (card header) and `label` (section inside a card).
- **Charts** — always through `ChartsAreaChart` / `ChartsBarChart` with `ChartTooltip` (the Unovis tooltip container is neutralised by
  the site's `theme.css`), optional deploy markers as dashed vertical rules.
- **Empty states** — `UEmpty`, never a hand-made centred paragraph: a `description` (plus a `title` when it needs two lines),
  `i-lucide-filter-x` when filters produced the emptiness, `actions` for the one-click way out. `naked` inside a card or a table (the
  default), `outline` when it stands alone where a bordered list would be.
- **SiteLink** — a small external-link icon button opening the public page of what is on screen.
- **Status tiles and verdict lines** — severity-ordered, one rolled-up verdict judged server-side.

## Do's and Don'ts

### Do:
- **Do** take tokens from the site's `web/layers/common/app/assets/css/theme.css`; never redeclare one in `main.css`.
- **Do** route every chart through the wrappers and pick the mark by what the series measures (flows = bars, stocks = lines).
- **Do** answer in one line and put the explanation behind `PanelTitle`'s info popover.
- **Do** use `success` / `warning` / `error` for health states, and show *unknown* as its own state rather than amber.

### Don't:
- **Don't** show a count that was not measured or is stale; drop the badge instead.
- **Don't** call `<Nc*Chart>` directly.
- **Don't** borrow the site's one-sided data axis for health: status here is genuinely two-sided.

## Drift from the site (recorded, not endorsed)

- Cards are 8 px outline boxes on the page colour; the site's are 16 px `surface` panes with a hairline and a keycap edge.
- Table cells keep Nuxt UI's padding rather than the site's 48 px rows: the portal is denser.
- The sidebar mark is a generic `i-lucide-shield`, not the M-check logo.

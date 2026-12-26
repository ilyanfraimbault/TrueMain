# Product

<!-- impeccable:product-schema 1 -->

<!--
Written by `/impeccable init` without a live interview: every fact below is taken from the repository
(`.claude/docs/features.md`, `glossary.md`, `decisions/*.md`, `web/layers/common/README.md`, `CLAUDE.md`,
`web/app/pages/about.vue`) or from the product owner's standing preferences. Lines marked
"(assumption — to confirm with the product owner)" are inferences the repository does not settle.
-->

## Platform

web

The public site (`web/`, Nuxt 4 + Nuxt UI v4) is a responsive web app. Its shared layer `web/layers/common` is
also rendered inside the desktop companion (`desktop/`, a Tauri v2 webview), which is a native wrapper around
the same pages and does not change the design language. The operator portal (`admin/`) is a separate web app
with its own context in `admin/PRODUCT.md`.

## Users

- **League of Legends ranked solo/duo players** who want to know how a champion is really played — the build,
  runes, matchups and tier of a champion as its specialists play it. They arrive from search
  ("<champion> build", "<champion> otp", "<champion> counter") or from the site's search palette, usually
  between games or during champion select, often on a second screen or a phone.
  (Situation and devices: assumption — to confirm with the product owner.)
- **Players looking up a one-trick**: who are the best mains of a champion, what does a given player's profile,
  rank history and match history look like, which accounts a known streamer or pro plays on.
- **Desktop-app users** (beta): the same shared pages, plus champion select, overlay and recordings inside the app.

UI copy is English only; there is no i18n and no account system (no sign-in, no RSO).

## Product Purpose

TrueMain is a free League of Legends statistics site that builds champion statistics **from the games of
players who actually main the champion** — true mains and one-tricks — instead of averaging everyone who
ever picked it (`about.vue`). Success is a player opening a champion page and trusting what it says enough to
play it: the build, the matchups and the tier come from people who have committed to that champion.

## Positioning

- The population is the product: champion pages are folded from **true mains** by default (the truemains
  toggle, where shown, widens to every tracked player), so a build reflects specialist play rather than the
  whole ladder.
- The **Truemain score** (0–100, always scoped to one champion) is the signature metric: how much a champion is
  "yours", from play-rate commitment and Riot mastery. The `/truemains` leaderboard ranks true mains by LP or
  by that score.
- Every figure is a measurement over a stated sample. Thin samples degrade with a warning, they never 404 and
  never show a fabricated number.

## Operating Context

Surfaces of the public site (all dark, English, Riot-API-derived):

- `/` — home: what the site does, search, two lifetime figures, a tier-list teaser, a truemains teaser and the
  desktop-app beta banner.
- `/champions` — the champion × lane directory (`UTable`), `/champions/tierlist` — the S→D tier list.
- `/champions/:slug` — the champion page, the richest surface: banner on the splash, KPI tiles, build tabs,
  item context ("why this item"), trend / scaling charts, matchup spread, synergies, truemains sidebar,
  mains comparison, server-rendered build summary.
- `/matchup` — the live matchup tool: a draft board like champion select, recommendation for a pinned role
  opponent and up to eight context picks.
- `/truemains` — OTP leaderboard; `/truemains/:nameTag` — a player's profile (ranked card with LP curve,
  activity grid, Truemain score card, mains, match history); `/truemains/:nameTag/champions/:slug` — the
  player-scoped champion page; `/truemains/favorites` — players and champions saved on this device.
- `/players/:slug` — a known player (pro, streamer, creator) and every account of theirs TrueMain tracks.
- `/about`, `/privacy`, `/terms` — text pages; `/download` — the desktop app's landing page.

Data comes from the Riot API (ranked solo/duo, queue 420 only), refreshed continuously by the ingestion
pipeline; aggregates are per patch and per elo bracket (default Master+).

## Capabilities and Constraints

- **Terminology** (`.claude/docs/glossary.md` is authoritative): *Truemains* (one word) in UI copy, never
  "main" unqualified; *OTP* is a narrower verdict and badge; *Truemain score*, never "dedication score" in copy;
  *position* is canonical ("role" acceptable in UI copy), *lane* means the laning phase; *champion tier* (S–D)
  vs *ranked tier* (Iron…Challenger) — never "tier" unqualified; *game* is what is counted; the UI says
  *region* for a platform; a *known player* is never called "persona" in the UI.
- Riot legal notice under every page (one `RiotDisclaimer` component); `/privacy` carries the analytics opt-out.
- Analytics: self-hosted Umami inside the CNIL consent exemption — no consent banner, no replay, no heatmaps.
- Favorites are localStorage only, capped at 30 per kind; matchups are not starrable.
- Share cards exist only for the champion page and the truemain profile.
- Every percentage prints as a whole number; one formatter per stat kind.
- Pages in `web/layers/common` render identically in the desktop app: any change there ships in both.
- Undecided: whether a light theme will ever exist — no (dark-only is a settled decision); whether accounts /
  sync will exist — not planned (assumption — to confirm with the product owner).

## Brand Commitments

- Name: **TrueMain** (one word, capital M). The page title template is `%s · TrueMain`; the brand is never
  repeated inside a page title.
- Mark: the M-check logo (`web/layers/common/app/components/AppMark.vue`, and `AppWordmark.vue` beside it with the name), rose-gold gradient.
- Dark-only, rose gold on near-black ink, built from Nuxt UI v4 components themed in
  `web/layers/common/app/app.config.ts`; no hand-rolled controls. Visual detail lives in `DESIGN.md`.
- Voice: plain, factual, short. A card is its title and its content — no explanatory subtitle, no method
  footnote; definitions live in a hover. No slogan, no eyebrow, no CTA band on the home page.
- A UI whose presentation has not been worked is removed rather than shipped raw.

## Evidence on Hand

- Live figures: games analysed and truemains tracked, read from the API (`GET /champions/overview`), rounded
  down. Nothing else may be stated as a number unless an endpoint or a measurement returns it.
- Real product captures: `web/public/desktop/dashboard.webp` and the HTML redraws of the app on `/download`.
- No testimonials, press, user counts, rankings against competitors or pricing exist; none may be invented.

## Product Principles

1. **Specialists first.** The default population is the champion's true mains; every widening is explicit
   and labelled.
2. **Every number is a measurement with its sample.** Show the count beside the rate, mark thin samples with
   a warning dot, drop what was not measured rather than filling it.
3. **Answer, then explain.** The figure or verdict is on the page; method and definitions sit one hover away.
4. **One component per idea.** A player, a match row, a rank emblem, a tier mark, a champion banner are each
   drawn by one component on every surface and in both apps.
5. **Remove before shipping raw.** Unworked UI is withdrawn, not left in place.

## Accessibility & Inclusion

- Skip link as the first tab stop; focus moves to `#main-content` on path changes; one `<main>`.
- Reduced motion respected (page transitions, the home eclipse backdrop).
- Affordance never comes from hue alone, because rose gold also means "good measurement".
- Colour-only data carries a text equivalent (tier chips' `aria-label` carries name, lane and rates).
- Target standard: WCAG 2.2 AA (assumption — to confirm with the product owner; no standard is written down).

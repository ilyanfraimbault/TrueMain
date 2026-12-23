# `web/layers/common` — what the site and the desktop app share

A Nuxt layer holding the pages the site (`web/`) and the desktop app (`desktop/app/`) render identically, and
everything those pages are built from: components, composables, utils, the design system (`app/assets/css/theme.css`)
and the Nuxt UI theme (`app/app.config.ts`). The site picks it up on its own (Nuxt registers `web/layers/*`); the app
lists it in `extends`. One file, one rendering: a change made here shows in both (#1732).

The admin portal does not extend it — it has none of these pages. What the site shares with the admin is server
code, in `web/layers/nitro` (its `README.md`, #1625), plus three files the admin reads here by path rather than
through `extends`: the design system (`app/assets/css/theme.css`, imported by `admin/app/assets/css/main.css`,
#2731), the font provider (`fonts.ts`) and the font files (`public/fonts/`). A change to `theme.css` restyles the
admin too; its Nuxt UI theme is its own (`admin/app/app.config.ts`).

A shared page is a component under `app/components/page/` (`<PageTierList>`). Each app's route file wraps it with
what is the app's own — the site's head tags and structured data, the app's `SharedPage` frame (scroll container,
and a `<Suspense>` so a tab changes before the page's first read is in, #1788) — and nothing else.

A page whose head depends on what it reads takes that read from its route instead: both routes call the same
composable and hand the result over (`useKnownPlayer` and `<PageKnownPlayer>`). The site awaits it, so its head and
status are in the first HTML; the app does not, and the page's skeleton stands until the read is in.

## Imports

- `#common/…` — this layer's `app/` directory. Never `~/…` from in here: inside a layer `~` is the *consuming*
  app's source dir, so a shared file would silently read whatever that app has at the same path.
- `#shared/…` — the site's `shared/` types and helpers. The layer pins the alias to `web/shared`, so the app reads
  the site's copy rather than keeping its own.

## Building from either app

The app installs only its own dependencies and never prepares the site, so nothing shared may lean on `web/` being
set up:

- `tsconfig.json` here and in `web/shared` — the bundler gives each file its nearest tsconfig, and for a shared file
  that would otherwise be the site's, whose references point into a `web/.nuxt` that does not exist in the app's
  builds. Both carry only emit options; type checking still runs through each app's `nuxt typecheck`.
- The app maps unresolved bare imports to its own `node_modules` (`desktop/app/nuxt.config.ts`), since TypeScript
  would look for them under `web/`.
- The typefaces — Inter and Geist Mono, every subset — are files in `public/fonts/`, resolved for both apps' @nuxt/fonts
  by the provider in `fonts.ts`, which imports nothing for the same reason; no build downloads a font (#1106).
- `desktop.yml` builds the app in exactly those conditions whenever this layer or `web/shared` changes.

## What each app provides

A shared page that calls a new endpoint needs it in the app shell's route table (`desktop/src-tauri/api-routes.json`;
`desktop/app/tests/api-routes.test.ts` fails until it is), and the endpoint on production
before the next app release (`docs/ci.md`, "Desktop releases").

The shared code calls these by name; each app defines them for its host. A signature drift fails that app's
typecheck.

| Name | Site (`web/app`) | App (`desktop/app/app`) |
| --- | --- | --- |
| `useApiFetch()` | `composables/useApi.ts` — the Nitro `/api` proxy, visitor forwarded during SSR | `composables/useApi.ts` — TrueMain reads through the shell (`api_get`, `api_post`), each a route of `desktop/src-tauri/api-routes.json`; `/static/*` answered from Data Dragon (`utils/static-endpoints.ts`) |
| `useChampionSlugs()` | `composables/useChampionSlugs.ts` — slugged `/champions/{slug}` | `composables/useSiteShims.ts` — the app's `/champions/{id}` |
| `useCanonicalIcon()` | `composables/useCanonicalIcon.ts` — IPX | `composables/useSiteShims.ts` — the CDN URL as given |
| `useCanonicalLoadingArt()` | `composables/useCanonicalIcon.ts` — IPX, at Data Dragon's own width | `composables/useSiteShims.ts` — the CDN URL as given |

Shared pages link to the site's routes as they are (`truemainProfilePath`, …). A route the app does not have — a
player's champion page — opens on truemain.lol in the browser (`desktop/app/app/pages/[...siteRoute].vue`), so the
shared code never asks which app it runs in. A player's profile is a route both have, on the same page
(`page/PlayerProfile.vue`), and so is a known player's page (`page/KnownPlayer.vue`).

The app's webview opens no new tab. A new-tab link in a shared page goes through the shell, which opens only a known
player's channels (`desktop/app/app/plugins/channel-links.ts`, `desktop/src-tauri/src/channels.rs`): a new external
link needs its host listed there. The app also bundles its icons at build time, so an icon from a new collection
needs that collection in its `package.json`.

What a host must supply rather than a name: the banner art of `PageHero` (`splashUrl` — the site through IPX,
`useCanonicalSplash`, the app straight from Data Dragon), and where an open match row reads its game. The match detail
asks `MATCH_DETAIL_SOURCE` (`utils/match-detail-source.ts`); unprovided it reads TrueMain (`useMatchDetail`), and the
desktop dashboard provides its own reader, which falls back to the player's client.

Two components are host-provided the same way, because neither can draw the site's way in the app: `SkeletonImage`
(the site's goes through IPX and fades in on `load`, which WKWebView never reports for late images) and `RankIcon`
(IPX). The site's live in `web/app/components`, the app's in `desktop/app/app/components`; the shared components use
them by name. Everything else draws from this layer, so it draws the same — the ranked card's LP curve included,
in plain SVG (`profile/ProfileRankChart.vue`), since it clips the curve per tier band, which vue-chrts can't host.

## The app's screens `/download` renders

The site's `/download` shows the app's champion select, overlay and recap by rendering the app's own components on
a sample (#2836): `draft/` (`DraftTopStrip`, `DraftLaneDuel`, `DraftSuggestionCard`), `overlay/`, `game/GameBuild*`
and `recap/`, with the types and pure helpers they read (`utils/build-path-view.ts`, `utils/recording-*.ts`). They
take plain props — names, portraits, figures, rows — and read nothing from the shell, the client or a store: the
app's own components (`DraftScreen`, `OverlayObjectives`, `RecapPlayer`, the recording page) do that and hand them
the result. A type they take mirrors the app's generated one structurally, so a field added on the Rust side fails
the app's typecheck where it hands its data over. Changing one changes `/download` too.

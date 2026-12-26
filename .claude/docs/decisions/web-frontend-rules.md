# Web frontend rules (hydration, fetches, icons, tooltips)

Part of the [decision log](../decisions.md). Format: **Decision** — why — `source`.

**"Client-only fetch" has to be enforced on the *side*, not merely intended — an immediate watcher is not client-only.**
`useTruemainFetch` (profile / rank-history / matches) is hand-rolled refs precisely because these payloads are
per-viewer and must never enter shared SSR HTML, but its initial run hung off `watch(..., { immediate: true })`,
which fires during SSR too. It then *won* the race: the page render is meanwhile awaiting its two SSR-enabled
static lookups (rune tree + summoner spells, external DDragon/CDragon calls), so a local
`/api/truemains/{tag}/*` hit resolved first and the profile landed in the server-rendered markup — while the
client's first, hydration render always starts in the loading state. Vue reconciled skeletons against
rendered content, hit `insertBefore: node is not a child of this node`, then crashed on a null component in
the patch loop, and `/truemains/{nameTag}` sat in its skeletons **permanently** on any full page load
(client-side navigation was fine — it hydrates nothing). The initial run is now `onMounted`, which cannot run
on the server. Consequence worth knowing: the SSR markup for a profile is *always* the skeleton branch — the
price of the no-cross-viewer-SSR rule, not an oversight, and "fixing" it by SSR-ing the profile reintroduces
the hang. The SSR `<title>` used to pay the same price (the raw `Name-TAG` slug); since #948 the pre-fetch
label is derived from the route slug alone (`truemainSlugLabel`, last-`-` split mirroring `NameTagParser`), so
SSR emits `Name#TAG` and the client's first render computes the identical value — the fetched identity takes
over once it lands. Anything pre-fetch that consults fetched data instead would reopen the mismatch.
Disabling SSR on the route or timing out the fetch were both rejected: neither addresses the mismatch, and
the route is a primary, indexable one — #862.
**Revised by #2359 (2026-11-01) for the profile read only:** what broke was a fetch the server ran and the client
did not see, not server rendering itself. The profile is public and keyed on the slug, so it now goes through
`useAsyncData` (`useTruemainProfile`'s `ssr` option) and rides the payload: server and client start from the same
data, and the banner, ranked card and mains are in the server HTML. Rank history, activity and matches keep the
`onMounted` rule above.

The rule covers anything else an immediate watcher can trigger, not just fetches. Its worked example was
`useErrorToast`, which registered its watcher under `import.meta.client`: the `if (!value) return` guard made
the SSR run a no-op only because every error ref wired to it happened to come from a `server: false` fetch —
true, unwritten, and untrue the day one was pointed at the server-rendered build summary or the leaderboard,
where a toast pushed during SSR serialises into the payload and pops up unprompted for every visitor served
that render — #1234. **The composable is gone** (#1661 removed the toast-on-page-load surface entirely), so
the example is history; the rule it illustrates is not. An immediate watcher that touches `useToast`, a
cookie or any other client-shaped state still has to be made client-only *structurally* — `import.meta.client`
is a build-time constant, so the watcher does not exist on the server at all — rather than relying on its
body happening to no-op there.

**A closed `enabled` gate resolves `success` with an empty model, so the gated composables expose their own
`pending`.** `useChampionScaling` and `useChampionTrend` hold their request
until the champion's lane lands, and while held they resolve the empty read-model — which reaches
`status: "success"` with nothing loaded. A consumer driving a skeleton off `status` therefore renders its
"no data" state for the whole (client-only) champion fetch and only then fills in. Each composable now
returns `pending = gate closed || isLoadingStatus(status)`, deliberately superseding Nuxt's own `pending`
(which only knows about the request), so the trap is composed away once instead of re-documented at every
call site — #1234.

**Every hand-rolled fetch composable carries a monotonic request token.** `useCompositionBuild`,
`useCompositionBuildGames`, `useTruemainSearch` and now `useTruemainFetch` (profile / rank history /
activity / matches) all drop a response whose token is no longer the newest. Without it `useTruemainMatches`
— which refires on page, position and championId — can let a slow page-3 response land after page 4's and
write its rows under a pager reading 4 — #1234.

**A backend request nobody waits for any more is cancelled, not left to run (2026-09-27).** Nuxt hands every
`useAsyncData` handler a `signal` and aborts it on unmount, on a key change and on a superseding refresh, but
the request only stops if the handler forwards it — none did, so clicking through pages or tabs left every
request of every page already left running to completion, backend reads included. Every handler now passes
`signal` to `apiFetch`, and the hand-rolled fetchers (`useTruemainFetch`, `useCompositionBuild`,
`useCompositionBuildGames`) abort their previous request when a new one starts, on `clear()` and on scope
dispose. The request token above still decides which response may be *written*; the signal decides which
request is still *worth fetching*. The Nitro proxy already aborts the upstream call when the browser drops
one, so the cancellation reaches the API. `tests/api-fetch/abort-signal.test.ts` fails on a backend call that
forwards no signal, in `web/app` and in the shared layer (`web/layers/common`, since 2026-12-17) — #1712, #2874.
The desktop app's own code is not scanned: its shell cannot stop a read already sent, so a signal there only
drops the answer, and its reads supersede one another through `useLatestRead` and the shell's `replaces` key.

**`onServerPrefetch` stays in the client bundle so `useId()` agrees across hydration; a table column never
renders an empty-string header (2026-10-04).** Every champion page load in a production build reported
`Hydration completed but contains mismatches`. Vue's `useId()` prefixes an id with the number of async
boundaries opened before it, and a component that registers a `serverPrefetch` hook opens one. Nuxt's
composable tree-shaking strips `onServerPrefetch(...)` from the client bundle, so a component that calls it
unconditionally opens a boundary during SSR and none during hydration. `@nuxt/icon`'s CSS-mode icon (behind
every `UIcon`) does exactly that, so every Reka/Nuxt UI id rendered after the header's icons came out as
`v-2-…` on the server and `v-0-…` in the browser. Dev builds skip the tree-shaking, so `nuxt dev` (mock API
included) never showed it, and only a production build does. `web/modules/keep-server-prefetch-on-client.ts`
removes `onServerPrefetch` from the client tree-shake list. The hook is never called in a browser, so the cost
is one registration per component. Nuxt's own `useAsyncData` already compensates the same way by hand (it
seeds `instance.sp = []` on the client). The fix applies to every caller, third-party ones included, rather
than patching `@nuxt/icon` or switching icons to SVG mode. The `/truemains` leaderboard had a second, unrelated
mismatch. Its follow column's `header: ''` renders nothing in the server HTML, but its hydration still claims a
node, so it swallows the slot's closing anchor. That column is now named by an `sr-only` `#follow-header` slot,
and no `UTable` column on an SSR page may use an empty-string header. To find the next mismatch, build with
`vite.define.__VUE_PROD_HYDRATION_MISMATCH_DETAILS__ = 'true'` and serve `.output` with `TZ=UTC`. A
fragment-anchor mismatch prints no detail even then, so instrument `logMismatchError` in the client Vue
runtime — #1590.

- **A row rendered on more than one surface sizes off its own width, not the viewport** (#967).
  `MatchRow` and `LeaderboardRow` are `@container`s. The same row sits full-width on a page, in a ~33rem
  drawer and in a sidebar, so a viewport `xl:` breakpoint told the narrow copy it owned the page and its
  fixed columns spilled into its own `overflow-hidden` clip — invisible on the surface it was tuned for,
  broken everywhere else. Content degrades by tier as the row narrows (compositions, then secondary stats,
  then the loadout wrapping onto a second line) rather than being cut off. `pages/dev/match-row.vue` renders
  the row at each tier width so the compact layouts are reviewable without reproducing the host surface.

- **A tooltip trigger keeps the same DOM element for the life of the component.** Reka reads the trigger node
  once, in `onMounted`, and binds the hoverable-content "grace area" `pointerleave` to that snapshot. A trigger
  that swaps its root element later — a `v-if` icon / `v-else` fallback box flipping over when the static data
  lands — leaves that listener on a detached node, so the tooltip opens normally and can then *never* close on
  pointer exit: sweeping across a row of icons piled every tooltip it touched on screen. Icon components that
  can render before their data therefore keep one unconditional root (`SkeletonImage`, which draws the text
  fallback itself via its `fallback` prop) instead of two branches. Item and perk icons never had the bug —
  they always rendered a single `SkeletonImage` — which is why the symptom looked specific to skill orders and
  summoners.

  Since #1585 the icon tooltips are not mounted until someone reaches for the icon (`GameTooltip/LazyTooltip.vue`:
  the first hover, and since #2726 a keyboard focus or a tap). That keeps this rule: Reka takes its snapshot when the
  card mounts, once, on the element it keeps for good. The pointer's next move enters the new trigger and opens it,
  so a hover opens nothing by hand; a focus is handed to the new trigger, whose focus opens it; only the arming tap
  opens the card itself, because that tap is over before the card exists. Arming does re-create the icon once (Vue cannot move the slot under the
  trigger), so a re-created icon whose picture was already painted comes back drawn — loaded, no fade,
  `decoding="sync"` — instead of loading again, which blinked it out and back on the first hover. Arming waits
  for the picture to be decoded in memory first: painted is not available, and an opaque `<img>` with no picture
  yet paints its alt text (`utils/icon-repaint.ts`).

- **Game-entity hover cards open above their icon, flipping below only when they must (2026-09-25, #1698).**
  `GameTooltip/LazyTooltip.vue` defaults `content` to `{ side: 'top' }` for every item, rune and spell card.
  Nuxt UI's own default is `bottom`, and Reka's collision avoidance flips a card that does not fit — so a card
  up to `70vh` tall opened below or above the same icon depending on the scroll position, and two icons of one
  build path could open on opposite sides. Collision avoidance stays on: forcing a side
  (`avoidCollisions: false`) would clip the tall cards at the viewport edge. A side placement (`right`, which
  also keeps the neighbouring icons of a row uncovered) was offered and the product owner chose the top.

- **A skeleton is the real component in `pending` mode, not a drawing of it.** The champion page's build
  section has two loading phases it cannot merge: the aggregate and the patch-pinned static bundles are
  separate fetches, and the ~95 DDragon icons only start downloading once the ids they resolve are mounted.
  So the reader sees *a* placeholder while the API answers, then the real panels with every icon still pulsing
  while the images land. `ChampionBuildTabsSkeleton` used to be a hand-drawn stack of grey blocks sized to the
  measured real heights: it reserved the space, but it was a second, unrelated picture, so a cold load visibly
  rebuilt itself the moment the API answered. It now renders `ChampionBuildTabs` itself over a placeholder
  aggregate (`app/utils/build-placeholder.ts`) with `pending` set — unresolvable ids, so every icon falls back
  to the same pulsing box `SkeletonImage` already draws mid-load, and every number is masked (`RateBadge`,
  the tab pickrate) rather than printing the placeholder's filler figures. The two phases become one
  continuous state whose only transition is the content filling in, the skeleton cannot drift when a section
  moves, and CLS is exact instead of estimated. `pages/dev/build-skeleton.vue` renders both skeletons with
  nothing to fetch, the same way `dev/match-row.vue` makes a row reviewable in isolation.

- **Icon slots are rendered from the ids, never gated on a resolved static lookup.** Same rule as the
  tooltip-trigger one above, from the other side. The build tabs' leading item/keystone icons were gated on
  `itemsMap[id]` / `runeTree.perks[id]`, so the whole tab bar reflowed when those deferred (~370 KiB, patch-
  pinned) payloads landed — and swapping the trigger element that late is exactly the case that leaves a Reka
  tooltip unable to close. The id is what answers "is there something here"; `SkeletonImage` already draws the
  loading box for a null icon. `itemSlots()` in `shared/utils/build.ts` exists for the same reason.

**Champion-page icons are slow because of browser queue depth, not the image proxy — measure the split before
"optimising" it.** The obvious reading of a slow champion page (~118 `/_ipx/**` requests, ~600 KB) is that the
proxy or Riot's CDN is slow. Splitting per-request timing on preprod says otherwise: **queue 2459 ms, server
65 ms, download 1 ms**, and the proxy answers 40 concurrent requests in 0.65 s. The cost is the browser holding
a burst of ~106 distinct, equal-priority image requests issued in one tick when the API data lands. So a
persistent/disk cache and a boot-time pre-warm were both **rejected**: they buy back tens of milliseconds of an
850 ms budget, while a disk cache on a public, unauthenticated route that accepts arbitrary modifiers is the
same disk-exhaustion class that already crash-looped this box (#680). Pre-warming was rejected additionally
because it fires ~500 requests at Riot and the volunteer-run CommunityDragon mirror on **every** boot, and this
stack has had restart loops. What is left is payload size and queue depth — #997.
↳ **Revised by #2425 (2026-11-03), at the product owner's request: both now exist.** The split above still holds
for a warm proxy; what it left out is the first visitor after a deploy, who waited on every worker's upstream
fetches. The two objections are answered rather than dropped: the disk cache (`server/utils/ipx-disk-cache.ts`)
is bounded by bytes and age and only keeps the shapes the site asks for (`isDurableImagePath`), and the pre-warm reads
that disk first, on a volume that outlives the container, so a boot or a restart loop fetches next to nothing upstream.

**`SkeletonImage` serves WebP; `RankIcon` deliberately does not.** At the canonical 64×64 fetch size the live
assets go champion 10194 B → 1100 B, perk 8933 B → 3396 B, item 6096 B → 2130 B with no visible difference —
the perk icons (thin bright line art over transparency) are the demanding case and survive it. It is **not**
applied globally: `RankIcon`'s sources are `.svg` and IPX passes them through as `image/svg+xml` today, so
forcing a raster format would trade a vector that stays crisp at any DPR for a 20 px bitmap. This is a
format decision inside the existing `<img>` + `useImage()` split, not a change to it — the `@nuxt/image`
policy (fixed-size icons use `<img>` + `useImage()`, real responsive images use `<NuxtImg>`) still stands.

**Every picture shows a skeleton until it has loaded (2026-10-06).** The product owner saw the home page's app
capture pop in over an empty box and asked for a skeleton under every image of the site and the app, as icons
already had. Icons go through `SkeletonImage` (lane glyphs and the search palette's mains included, given up as
plain `<img>`s for it); a large picture through `SkeletonPicture`, which serves the site's own pre-sized files
as given (a root-relative path, never an upstream URL); `RankIcon` and the `Account` avatar carry their own.
A transparent picture (rank crest, lane glyph, rune) needs the skeleton taken down on `load`, an opaque one
can simply be drawn over it. The one exception is the icons inside a build summary sentence, where a pulsing
box mid-line reads as a broken word — #1949.
A match row's ten composition icons (`MatchRowTeams`) are plain `<img>`s on the canonical URL since #2129 —
twenty rows a page made them 200 component instances for 16 px glyphs with no tooltip — and keep their skeleton
as their own background (`img-skeleton`, theme.css, the app's mechanism), taken off on `load`.

**Every icon URL is built by one helper, so one asset is one cache entry.** `useCanonicalIcon()` is the
only place that decides fetch size and format; `SkeletonImage` calls it, and so does each component that
deliberately renders a plain `<img>` instead (the inline icons of a build summary sentence). The lane glyphs
and the search palette's trailing icons were plain `<img>` too, until every picture got its loading
skeleton (#1949). Hand-writing `ipx(...)` per call site is what this
replaces, and the drift was real: the same position glyph was being fetched at 12, 20, 22 *and* 64 px —
four downloads and four cache entries for one image — while the search palette bound the **raw Data
Dragon URL**, shipping a 120×120 PNG (30 267 B, straight from Riot's CDN, uncached by us) into a 20 px
box. Measured on preprod after the change, that icon arrives in **1 446 B**.

Note the number the canonical size deliberately gives up: fetched at the palette's own 20 px it would be
306 B, roughly five times smaller again. It is fetched at 64 px anyway, because a *second* size is a
second cache entry — the same champion portrait already exists at 64 px from every other page, so the
canonical URL is usually a cache hit costing nothing, while a bespoke 20 px variant would always be a
fresh download. Sizing per call site is the local optimum and the global mistake; that is the whole point
of the helper. `RankIcon` remains the one deliberate exception, for the SVG reason above — #1000.

**The `/_ipx/**` cache evicts by patch, keeping the current patch and the two before it.** Every source URL is
patch-pinned, so a release turns the whole catalogue over at once and strands the outgoing patch's bytes in the
64 MB budget precisely when the cache is cold. The sweep runs **only** when a newer patch is first observed, not
as a check on every write: the champion page has a patch filter, so old-patch URLs are legitimate traffic, and
evaluating expiry per write would store and immediately drop each of their icons, leaving old-patch browsing
permanently uncached. The window is the three newest patches *observed* rather than `newest - 2` arithmetic, so
a season rollover (16.1 after 15.24) keeps the right three — `server/utils/ipx-patch-retention.ts`, #997.

## `web/` and `admin/` share their server code through `web/layers/nitro`, no longer as labelled copies (2026-10-19, revises 2026-08-26)

The two apps are deliberately separate — different auth, different rendering mode (`ssr: false` in the admin),
different deploy — and there is no shared package to hold common code. That is not changing: a package would
couple two release cadences to save a few dozen lines. But two files *were* copied between them and then
drifted **in both directions**, which is the failure mode worth guarding against, not the duplication itself.

By the time it was caught (#1226), `server/api/static/champions.get.ts` existed twice with each copy carrying a
fix the other was missing. The admin had re-inlined an **uncached** `resolveLatestPatch()`, undoing #947 — and
worse there than on the web, because the admin renders client-side, so that DDragon round trip ran once per
page load rather than once per SSR. Meanwhile the admin had added a `?patch=` format guard that the web — the
only *public* app — never received. `shared/utils/ddragon.ts` had drifted too: same code, comments edited
independently on each side, and the #966 alternate-mode floor pinned by a test on the web side only.

The rule that came out of it: a file duplicated across the two apps **says so in a header naming its twin**, and
the behaviour it encodes is pinned by a test in *both* suites. Labelled copies are `shared/utils/ddragon.ts`,
`server/utils/ddragon-patch.ts` and `server/api/static/champions.get.ts`; the champion handlers differ only by
the admin's `requireUserSession` gate, so any other difference in a diff is a regression, not a variant.

**A root-level Nuxt layer shared by `web/` and `admin/` was weighed and rejected (2026-09-17, #1623).** The
argument against a package does not apply to a layer: a local layer has no version and is never published. That
layer lost on build plumbing instead. The images build from `./web` and `./admin` contexts, so a root-level
`layers/` directory is invisible to both Docker builds. Each app also has its own `node_modules` and the repo root
has none, so bare imports inside layer files have nothing to resolve against. Adopting it would have meant moving
both production builds to the repo root, giving the layer its own dependency story, and making the CI `changes`
gate run both apps for it. All of that to share about 300 near-identical, rarely touched lines (`proxy-path`,
`abandoned-request`, `log-forwarder`, `log-forwarding`). The pairs that really drifted need their differences
reconciled whatever the mechanism, and a layer does not do that for them.

**A layer now exists, between the site and the desktop app, not the admin (2026-10-01, #1732; #1684).** The desktop
app (#1671) was the "shared surface grows substantially" trigger #1623 named, and #1732 (#1741–#1756) took the
layer route for it: the pages the app renders identically to the site, and everything they are built from, live in
`web/layers/common` (`decisions/desktop.md`, the layer's `README.md`). Putting the layer *inside* `web/` is what
removes #1623's objection for that pair: the site's image still builds from `./web` alone, and the desktop app is
not Docker-built, so it extends `../../web/layers/common` directly. The admin does **not** extend it. For the admin
the 2026-09-17 reasoning still holds unchanged: its image builds from `./admin`, where `web/layers/common` is as
invisible as a root-level `layers/` would be, and the web↔admin shared surface is still the few hundred lines
above. Web↔admin sharing therefore stays on labelled twins. That pairing has not been re-decided since #1623; its
revisit condition is unchanged — the shared surface growing substantially, or the image builds moving to the repo
root for another reason.

**The admin extends a layer inside `web/` too, and the twins are gone (2026-10-19, #1625; product owner's call
of 2026-10-05).** #1625 was first scoped as a CI check comparing the declared twin pairs; the owner chose to remove
the pairs instead of guarding them, and the desktop layer had shown how: a layer *inside* `web/` costs the site's
image nothing. Of the eight files that existed twice, `web/layers/nitro` holds the six server ones —
`proxy-path`, `abandoned-request`, `log-forwarder`, the `log-forwarding` plugin, `ddragon-patch` and the champion
list endpoint; the other two, `shared/utils/ddragon.ts` and `shared/types/static-data.ts`, stay in the site's
`shared/`, which the admin now reads through its `#site-shared` alias (`web/layers/nitro/README.md`). It is its own layer, not `web/layers/common`, because the desktop app has no Nitro
server and must not pick up server plugins, and the admin has no use for the shared pages.

**The desktop app shapes Data Dragon with the site's code (2026-12-17, #2886).** The app has no server, so its
webview fetches Data Dragon and Community Dragon itself; it used to shape the files with a hand-kept port of the
site's static handlers, which drifted (its items carried `from` and `maps`, the site's did not). The pure shapers —
raw JSON in, `shared/types/static-data` out — and the version pick live in `web/shared/utils/static-data.ts`; each
host keeps its own fetching, caching and errors (Nitro's cached handlers and 502s, the app's once-per-launch
loader). The items shape is the union: the site's `/api/static/items` carries `from` and `maps` too, though only
the app reads them, rather than the shaper growing a per-host option.

- **The build plumbing #1623 priced was smaller than feared.** The admin image still builds from `./admin`; the
  layer and `web/shared` reach it as a second, named build context (`web=./web`, copied in by `admin/Dockerfile`),
  so nothing moved to the repo root. The bare-import worry did not materialise either: the layer imports only
  `h3` (types) and `node:os`, and Nuxt maps `h3` to the consuming app's own copy.
- **The drifted pairs were reconciled on the site's side.** Every difference was a web-only addition (the exported
  versions URL, extra helpers and item fields) or a comment; the admin copies were strict subsets.
- **What differs between the apps is provided, not forked**, like the desktop layer's `useApiFetch()`: each app's
  `logForwardingTarget()` names its process and API, and the admin gates `/api/static/*` behind the operator
  session in its own middleware (`admin/server/middleware/static-session.ts`). A missing provider fails that app's
  typecheck.
- **No drift check.** With no pair left there is nothing to compare; the admin's duplicate tests were deleted, the
  site's suite pins the one copy, and the CI `changes` gate runs the admin's jobs when the layer or `web/shared`
  changes (`docs/ci.md`). The copies left elsewhere differ by design rather than drift: the admin's `riot-id.ts`
  has its own operator-facing contract, and the desktop app's `SkeletonImage` and `RankIcon` twins are the
  host-provided components that draw what the site's cannot (`web/layers/common/README.md`).

`PATCH_PATTERN` (`^\d+\.\d+\.\d+$`) sits next to `normalizeDataDragonPatch`, which produces the value it
validates — that function expands the short `16.5` form the backend scopes expose and passes everything else
through untouched, so it is a shape fixer and never a guard. Every static endpoint interpolates the result into
a CDN URL *and* uses it as a cache key, so an unvalidated `?patch=` is both a path-injection vector and an
unbounded-cache-key vector: one entry per distinct string, held for the payload TTL. The guard lives in
`normalizeRequestedPatch` and covers all four web static endpoints, not just the champion list.

## SSR calls to the site's own `/api` forward the visitor, and a failure is never cached as an answer (2026-09-14)

**Decision:** a fetch that can run during SSR and reaches the backend through `/api` goes through
`useRequestFetch()` (or `useFetch`, which already does), and a server handler that fans out to `/api` forwards
the visitor's `X-Forwarded-For` — that header only. A cached server function stores an upstream's 404, but
rethrows a 429, a 5xx or an unreachable upstream so that nothing is stored — #1557.

On the server, a bare `$fetch('/api/…')` is an in-process call that carries none of the incoming request's
headers. The proxy then calls the API from the web container with no `X-Forwarded-For`, and the API — which keys
its rate limit on that header since #1546 — puts every SSR call of every visitor in one bucket: the site-wide
ceiling #1546 removed for browser calls. The `/truemains` leaderboard's first page and the champion page's build
summary were the two SSR paths affected; every other page fetch is `server: false`, and the static endpoints talk
to Data Dragon, not the API.

- **Only that one header crosses into a cached handler.** The champion summary is shared by everyone who hits
  the same slice key; forwarding the rest of the triggering visitor's request (cookies, `If-None-Match`) into a
  response other people receive is how a cache serves one person's variant to all. The visitor whose view misses
  the cache is the one charged for the fan-out, which is what the limit is for.
- **A 429 used to be cached for five minutes as an empty summary.** Every upstream failure was folded into
  `null`, and `null` is what the cache stored, so one throttled request blanked the paragraph for the whole slice.
  A 404 still degrades and is cached — it is the slice's answer. Anything else fails the cached loader, and that
  one view gets the empty summary, without a second fan-out against an API that just asked for less traffic.
- **The proxy does not rewrite `X-Forwarded-For` from `getRequestIP`.** h3 returns the header's *first* entry,
  the one a client writes; the API reads the *last*, the one the edge appends. Normalising it in the proxy would
  reopen exactly the spoofing #1546 closed, so the header passes through untouched and the edge stays the only
  writer that counts.

## Static game data is cached by the browser for the hour the server caches it (2026-09-15)

**Decision:** successful `/api/static/*` answers carry `Cache-Control: public, max-age=3600,
stale-while-revalidate=86400`, added by a Nitro `beforeResponse` hook, never to an error — #1584.

- **Why.** A reload of a prod champion page downloaded 684 KB of static data again (7 of 12 calls), and its icons
  waited for it, while bundles and images came from the browser cache. The client cache
  (`app/utils/static-cache.ts`) dies with the page.
- **The same hour as the server cache**, so a new patch reaches a visitor no later than the server itself serves
  it; `stale-while-revalidate` keeps a reload past the hour from blocking on the network.
- **A hook, not a route rule**, because route-rule headers are set before the handler and would make a failed
  lookup cacheable too.

## A champion page builds only what is on screen: hidden build tabs and unreached tooltips wait (2026-09-15)

**Decision:** a build tab's panel is mounted the first time the tab is opened and kept afterwards, and the item,
rune and spell icon tooltips mount on the first hover, focus or tap (#2726) — #1585.

- **Why.** A prod champion page spent about 9.6 s of main-thread long tasks in its first 14 s (longest 2.1 s),
  delaying its second wave of fetches by 2 s after the data it needed had arrived. A CPU profile of the page
  put the time in Vue's component creation and patching and in Nuxt UI / Reka's per-component prop, context and
  class work, not in the app's own code: the cost was the number of components. Three build panels were fully
  mounted on load, and every icon was a `UTooltip`.
- **Kept after first open**, so switching back to a tab is instant and keeps its state; a new set of builds
  starts over on its first tab.


## Focus moves to the content only when the path changes (2026-09-17)

**Decision:** after a client-side navigation, focus moves to `#main-content` (the `UMain` in `app.vue`) only when
the path changed and the navigation is not the initial one; the skip link focuses the same region without writing a
hash to the URL — #1616.

- **Why path, not any navigation.** The champion page's filters, the leaderboard pager and the player page's match
  filters are `router.replace` calls on the same path. Moving focus there would pull the keyboard out of the control
  the reader is still operating, one click at a time.
- **After `page:finish`, not in `afterEach`.** The guard runs before the new page is mounted; focusing then parks the
  keyboard in front of the outgoing page.
- **`preventScroll` on both paths.** `<main>` starts under the sticky header, so `focus()` with scrolling aligned its
  top with the viewport's and hid the page's first row behind the header; the next Tab scrolls to its own target.
- **One `<main>`, owned by the shell** (#1615). Pages render a single non-landmark root: two nested `main` landmarks
  made "jump to main" ambiguous, and page transitions need a single root element.

## Render-time behaviour is tested inside the Nuxt runtime, in a vitest project of its own (2026-09-17)

**Decision:** `web/` runs two vitest projects from one `npm test`: `unit` (pure functions, bare happy-dom, no
Nuxt) and `nuxt` (`@nuxt/test-utils`, `defineVitestProject`), whose tests live in `web/tests/nuxt/` — #1620.

- **Why.** The bugs that cost the most on this app were render-time ones — lazy-hydration mismatches
  (#834/#837), an immediate watcher firing during SSR (#1234) — and the unit suite has no runtime to mount a
  component in, so none of them could be asserted.
- **Separate projects**, so the runtime's boot cost never lands on the fast suite and a runtime flake never
  blocks a pure-function test.
- **What the runtime suite pins today**: the champion build section's skeleton → tabs transition, driven by
  the real `useChampion`, and `useLazyHydrationSnapshot` hydrating against its SSR value — with a control test
  proving the harness does report a mismatch when the live value is bound directly.
- **A test that needs auto-imports, `#components`, `useState`, routing or a hydration path goes in
  `tests/nuxt/`**; everything else stays a unit test.

## Backend calls go through `useApiRead` / `useApiFetch`, not a bare `$fetch('/api/…')` (2026-09-17, revised 2026-12-15, 2026-12-17)

**Decision:** `useApiFetch()` is the one fetcher the web app calls the backend with — each app provides its own
(`app/composables/useApi.ts` on the site, the desktop app's shell fetcher), so the layer's code is host-agnostic
— #1619. Every keyed read goes through `useApiRead` (`layers/common/app/composables/useApiRead.ts`): one
`useAsyncData` entry per key, the request made with the host's fetcher and Nuxt's abort signal, and the usual
logic as options — `nullOn` (a 404 that means "empty", or any failure of a read whose absence is its answer),
`accept` (a 2xx missing its payload reads as null), `gate` (an input the key does not carry), `default`,
`server`, `lazy`, `getCachedData` (a read that stashes an answer under another key). Paths are relative to
`/api`, which `useApiFetch` owns and a caller cannot override.

- **Why.** The #1557 rule (an SSR-capable call must go through `useRequestFetch()` so the visitor's
  `X-Forwarded-For` reaches the API's rate limiter) was enforced by memory. `useApiFetch` resolves
  `useRequestFetch()` itself, so a new call site forwards by default. `tests/nuxt/use-api.test.ts` pins it
  by swapping `useRequestFetch` for a spy, and `tests/api-fetch/no-bare-api-fetch.test.ts` fails on any new bare
  `$fetch('/api/…')` outside a list that may only shrink.
- **Why one read helper (revised 2026-12-15).** `useApi` (a `createUseFetch` wrapper), hand-written
  `useAsyncData` + `useApiFetch` handlers and `useApiRead` coexisted, and the hand-written ones restated what
  `useApiRead` covers: a 404 → null `try`/`catch`, a `watch` list naming the key's own inputs, an `enabled`
  flag. `useApi` and `createUseFetch` were removed; the key, not a watch list, is what refetches a read, so a
  read's key carries every input its request does — #2860.
- **Errors are normalised once, after ofetch's retry.** An HTTP failure is rethrown with its status and the
  `describeFetchError` copy as its message — never the proxied URL or the backend's body — so a stray
  `{{ error.message }}` or `error.vue` cannot print either. The status survives, so `nullOn` and handlers still
  branch on `fetchErrorStatus`. A failure without a status (network drop, abort) passes through untouched: Nuxt
  recognises a superseded request by its `AbortError`. Normalising in an `onResponseError` hook was rejected —
  throwing there skips ofetch's retry of a 5xx / 429 GET.
- **Keys are unchanged by a migration.** A read moved onto `useApiRead` keeps the key it had byte for byte, and
  the `server` / `lazy` it had (a read a page awaits during SSR stays awaited); `tests/nuxt/api-read-keys.test.ts`
  writes out every key and request. Calls sharing a key keep identical options (Nuxt 4's singleton
  data-fetching rule).
- **Everything under `/api` counts, `useFetch` included (2026-12-17).** The site's own Nitro routes
  (`/api/desktop/release`, `/api/champion-summary/…`, `/api/truemain-identity/…`) are read through
  `useApiFetch` like the proxied ones: a caller does not need to know which side of the proxy answers, and
  gets the same normalised errors and edge-maintenance reload either way. `useFetch('/api/…')` forwards the
  visitor but skips both, so the guard catches `useFetch` / `useLazyFetch` on an `/api` literal as it does a
  bare `$fetch`; `/download`'s release read moved onto `useApiRead` — #2874.
- **The hand-rolled fetchers stay apart** — `useTruemainFetch` and its consumers, `useCompositionBuild`,
  `useCompositionBuildGames`, `useTruemainSearch`: per-viewer payloads, client-only by construction, with
  monotonic request tokens. `useAsyncData`'s shared payload is exactly what they must never enter (#862, #1234).

## The three text pages are cached at runtime (`swr`), never prerendered (2026-09-18)

**Decision:** `/about`, `/privacy` and `/terms` carry a `swr` route rule of one hour — Nitro renders them once
per container and serves the cached HTML afterwards, revalidating in the background. `prerender: true` was
tried first (#1617) and rejected.

- **Why not prerender.** Nuxt inlines `runtimeConfig.public` into the rendered HTML, so a page emitted by
  `nuxt build` carries the *build* environment's config and the client keeps it for the whole visit. Measured
  on a production build served with preprod's env: a visit landing on `/about` loaded no Umami script on that
  page *or any page reached from it*, lost the footer's `env · version` stamp, and emitted the prod canonical
  URL. That reverses the promotable-image decision (`runtimeConfig.public` is read at runtime so one image
  moves from preprod to prod) — re-reading each value on the client instead would leave the same trap for the
  next `runtimeConfig.public` consumer.
- **Why one hour.** The TTL matches the champion slug map's own server cache
  (`web/layers/nitro/server/api/static/champion-slugs.get.ts`), the only backend-derived value in these pages' payload, so a
  cached page is never staler than a freshly rendered one.
- **Measured**: served locally, a cached response answers in ~3.5 ms against ~117 ms for a full render, and
  the env, version, Umami host/id and canonical URL are the running container's.

## A page awaits its API data in setup; the loading bar covers the wait (2026-09-23)

**Decision:** on a client-side navigation, each page awaits the TrueMain API fetch it renders from before it
mounts — `await` in `<script setup>`, on a non-`lazy` `useAsyncData` or a composable's `ready` promise — and
`AppLoadingBar` (Nuxt's `useLoadingIndicator`, under the sticky header) is the feedback for that wait. The
destination opens on its data; only the static-data phase (DDragon / CommunityDragon lookups and icons) keeps a
skeleton after it — #1689.

- **Why.** A navigation used to swap to the destination at once and play its skeletons twice — once for the
  API, once for the statics and icons — so every page change flashed an empty page between two real ones. This
  is Nuxt's documented blocking-fetch model: `<NuxtPage>` wraps the page in `<Suspense>`, and the old page stays
  mounted until the new one's setup settles.
- **Hard loads are unchanged.** `server: false` fetches resolve at once during hydration (Nuxt defers the
  request to `onBeforeMount`), so SSR and the first client render still agree on the skeleton. `useTruemainFetch`
  runs its first request during setup only when nothing is being hydrated, and after mount otherwise — the
  per-viewer payload still never reaches the server render (#862).
- **Await at the end of setup.** Every fetch is started first and the page awaits them together as its last
  statement: an `await` in the middle would start whatever follows only after it resolves.
- **What does not wait.** Static lookups, the champion page's secondary panels (lazy, hydrate-on-visible), the
  favorites cards (bounded fan-out, #872) and same-page refetches (filters, pagers — no `<Suspense>` involved)
  keep their own skeletons. `useChampionSeoName` stays awaited on the server only: a `<head>`-only value is no
  reason to lengthen the wait.
- **Consequence for page transitions**: the View Transitions API freezes the frame for the whole wait, bar
  included, so the transition moved to Vue's `<Transition>` — see `design-system.md`.

## A patch Data Dragon has not published yet falls back to its newest version (2026-09-23)

**Decision:** `/api/static/*` resolves the requested patch against DDragon's published version list before
building a CDN URL — the newest build of the requested `major.minor` when there is one, DDragon's newest
version otherwise — instead of trusting `normalizeDataDragonPatch`'s `major.minor.1` guess — #1693.

- **Why.** Riot ships a patch hours to days before DDragon publishes it, and the front end asks for the patch
  the *API* reports, i.e. the live game patch. The unpublished CDN path does not 404, it answers the bucket's
  **403 AccessDenied**, and `/api/static/{items,champions,summoner-spells}` all failed at once. The champions
  page blanks when any one of its four static sources errors, so the whole page read "Failed to load the
  champion list" for the first part of every patch cycle — which is exactly when a build site is most useful.
- **Stale assets beat no page.** Item names, champion names and icons barely move between two patches; the
  numbers on the page are the API's and stay on the requested patch either way.
- **Not new thinking**: the ingestor already does this for champion statics
  (`Data/Statics/DataDragonChampionStaticsProvider`) and `api/static/rune-tree.get.ts` does it for
  CommunityDragon's mirror-image lag. The DDragon side of the web app was the one that never got it.
- **A patch DDragon does publish is still pinned** to that exact version — the fallback must not become a
  silent upgrade to latest, or an older patch's page would render with current assets.
- **Matching on `major.minor`**, not on the exact string, also covers DDragon numbering a build something other
  than `.1`.
- **One cached version list** (`loadDDragonVersions`, SWR, hours) now backs the resolution *and*
  `/api/static/versions`, so the patch selector can only ever offer patches resolution is done against.

**A public section card is its title and its content — no explanatory subtitle, no method footnote (2026-09-25).**
`SectionCard` still takes a `subtitle` prop, but no public page passes one any more: the champion page's
Trend / Scaling / Synergies / Matchups / Truemains / mains-comparison cards, the builder's "This matchup"
strip, and the intro lines of `/champions/tierlist` and `/truemains` all printed a sentence restating what the
section obviously was ("Win rate by game length. A rising line means…"), and the synergies card added a
three-line method footnote plus a sample line under the trio list. The product owner judged them noise on
every visit for information nobody reads. Where a term genuinely needs defining, the definition goes one
hover away (the `Synergy` column header's `title`, the builder stats' hints), never printed under the
section. A functional caveat the reader would otherwise get wrong survives as the one short line it needs
(favorites: "Saved in this browser only."). The internal `/dev/design-system` page keeps its subtitles — it
is documentation. Same direction as the player performance panel (#918 follow-up) and the "why this item"
card (#1465) — #1699.

## The full-page lists are `UTable`s, sorted and paged by the API (2026-10-01, revised the same day)

`/truemains` and `/champions` used to draw each line as a free-standing card (`LeaderboardRow`, the
`ListRowSurface` rows of the directory) whose columns were positioned by flex spacers, every figure carrying its
own micro-label (`590 / GAMES`). The desktop app had already moved its two lists to tables, because a
spacer-positioned column follows whatever its neighbours measure (a long Riot ID or a missing build shifted the
columns off line, 2026-09-30, #1719), and the product owner asked for the site to read the same way. A first pass
drew the tables as hand-built CSS grids (#1726); the same day the owner asked for Nuxt UI's `UTable` with slots
instead, so the lists get the table's sorting and the page never downloads the whole list (#1734).

- **`UTable` with cell and header slots** (`leaderboard/TruemainsTable.vue`, `Champion/DirectoryTable.vue`). A
  real `<table>` lines its columns up by construction; the hand-built grid, its shared template constants and the
  "a hidden cell must also leave the template" contract are gone.
- **Columns drop by container width through column `meta`**: the table is the `@container`, and a column hidden
  at a width carries the same `hidden @…:table-cell` on its `th` and its `td`, from one column definition. Phone
  keeps the identity, the main / the lane and tier, and the figures the list is about (score and rank; win and
  pick rate). The identity column takes `w-full max-w-0`, the auto-layout way to make it absorb the free width
  and truncate instead of forcing a horizontal scroll. Cells tighten under `@xl`.
- **Sorting is manual and lives in the URL.** A header (`TableSortHeader`) tells the table which way to go; the
  table emits the new order, the page writes it to the query string, and the API answers with the page in that
  order (`sortingOptions.manualSorting`: the table never reorders rows itself, and a page of 25 sorted in the
  browser would be a lie about the other pages). The leaderboard sorts on its two server orders only — Rank (LP)
  and Score — both descending; the "Sort by" select went, two controls for one state would drift. Clicking the
  column already sorting is not a change and does not reset the page. The directory sorts tier, win, pick and ban
  rate and games, both ways, through `GET /champions/directory` (see `product-directory-and-tiers.md`); the
  defaults leave the URL bare. Games/KDA/WR on the leaderboard are not sortable: the API would have to rank the
  whole population on them.
- **A row's destination is a real link inside it; the whole-row click is a mouse convenience, not a stretched
  link.** In Safari a `<tr>` with `position: relative` does not contain absolutely positioned children (WebKit
  291407), so an overlay link cannot span a table row. The link is the row's name: the directory's champion name
  (labelled with its lane, the champion's two lines go to two pages) and the leaderboard's player identity
  (`Open {Riot ID}'s profile`). The row itself is not a Tab stop and the tables do not pass `@select`: the current
  `UTable` renders a selectable row as `tabindex="0"` with no role and no name, so a screen reader landed on a row
  it could not name or act on (#2729). The table listens for clicks instead (`openClickedRow` in
  `utils/table-rows.ts`) and follows the clicked row's `data-row-link`; Ctrl/Cmd and middle click open a new tab.
  The identity, the champion links and the follow star stay their own controls (clicks on links and buttons are
  theirs). This reverses the button-style row of #147.
- **Loading**: the leaderboard page awaits its first page, so the table is never cold there; the directory is
  client-only (#149) and renders placeholder rows through the real columns, each cell a skeleton, so nothing
  moves when the data lands. A refetch keeps the rows and runs the table's bar under the header.
- **Theme in `app.config.ts`** (`ui.table`): the table is a `surface` card; header labels restate `stat-label`
  as plain utilities (a `@utility` loses the cascade to the stock `th` classes); the selectable-row hover is
  `bg-accented`, since the stock `bg-elevated/50` is the card's own fill.
- **The compact `LeaderboardRow` stays** for the surfaces that are not a page of their own — the champion-page
  sidebar and the design-system page.

## A player is drawn by one `Account` component (2026-10-01)

The site drew a truemain's identity — profile icon, name, #tag, region flag — by hand in six places, with six
avatar radii, two name weights, two tag sizes and two flag sizes, and rebuilt `/truemains/${slug}` inline in eight.
`Account.vue` (#1734) is now the one drawing: the leaderboard table, the champion-page sidebar row, the homepage
panel, the favorites cards, the profile header and the builder's games drawer.

- **Built on `UUser`, avatar through `UAvatar`.** UUser's link is an overlay inside its own `relative` root, so
  the whole identity is one target without an <a> around it, and it works inside a table row. `to` defaults to
  the profile; `false` renders no link, for a parent that is the link already (a sidebar row's overlay, the
  homepage row, the profile page itself).
- **Sizes, not variants**: `xs` (18px, the drawer's inline chip, `layout="inline"`), `sm` (table), `md` (homepage,
  the app's build mains), `lg` (sidebar row, favorites, the app's player card), `xl` (72px, the profile banner of
  `PagePlayerProfile` — the profile, the player-scoped champion page and the app's dashboard — which replaces the
  name line through `#name`).
  Slots carry the per-surface extras: `#badge` (OTP), `#subline` (ranked text, level, the client's status),
  `#avatar-badge` (a mark on the picture's edge: the app's summoner level and status dot).
- **Every player identity goes through it, on both apps** (#2027): the profile banner (`PageHero`'s `#identity`
  slot), the app's build mains and its sidebar player card joined the list. A surface that needs something
  `Account` cannot draw gets a size or a slot, never a hand-written icon + name + flag.
- **Rounded squares**, not UAvatar's default circle: profile icons are square art (product owner's call).
- **The icon is a plain `<img>` on the canonical cached URL** (`as: { img: 'img' }` + `useCanonicalIcon`):
  UAvatar would otherwise render NuxtImg with a srcset — a second cache entry for an asset the rest of the site
  fetches (#1000). It is keyed on its URL so a re-used DOM node never shows the previous player's picture, it
  requests nothing for icon id 0 or a missing id (the API's "never resolved"; the favorites card used to request
  `profileicon/0.png`), and a missing or failed picture shows the user glyph.
- **The search palette keeps `SkeletonImage`**: it re-fills the same row DOM on every keystroke and blanks to a
  skeleton between two pictures, which is what a palette wants. Its truemain row is still one component
  (`search/SearchTruemainItem.vue`), with the leaderboard's lanes and rank crest.
- **A Riot ID is written one way: `gameName#tagLine`** (`riotIdLabel` in `shared/utils/truemain-path.ts`, #2027) —
  the client's spelling and the typed form, so a title, breadcrumb, accessible name or tooltip can be pasted back into
  a search. The bare name for an account without a tag line. `Account` draws the two halves as separate spans.
- **Every profile link goes through `shared/utils/truemain-path.ts`** (`truemainNameTag`, `truemainProfilePath`);
  `favoriteNameTag` and `truemainChampionPath` build on it.

## A match is drawn by one `MatchRow` component (2026-10-13)

The profile pages and the app's dashboard drew a game with `MatchHistoryRow` (54 px, result edge and wash, queue,
LP or duration, CS/min), while the favorites cards, the player-scoped champion page and the builder's games drawer
kept the older `MatchRow` (a tinted card, no result label). The same game looked different on a player's favorites
card and on their profile, and the loading states split three ways. The profile's design is now the only
`MatchRow` (#2020).

- **One component per column** (`MatchRowPortrait`, `MatchRowResult`, `MatchRowKda`, `MatchRowStats`,
  `MatchRowLoadout`, `MatchRowTeams`, `MatchRowPerformance`); the row file holds the layout, the tiers and the
  accordion. The column wrappers carry the `@container` tiers, so every tier reads in one file and
  `MatchRowSkeleton` mirrors them.
- **The host differences are props and a slot, never a second row**: `nameTag` is optional (a static row without
  it), the queue label is derived inside the row, the app's "Watch" button goes in `#actions`, and a game with no
  performance score (the client's own) shows none.
- **Tiers, narrowest first**: the bare line (portrait, K/D/A, build, score) fits a 320 px container; the chevron
  comes back at 22rem, compositions at 29rem, LP/duration + CS/min at 33rem, result + queue at 39rem. The
  compositions come before the stats — they are what a drawer row is read for — and the result column last,
  since the edge mark already states it. That edge mark goes from 39rem (`@[39rem]:hidden`): where the label
  says the result, a 3 px bar is only the shape of a rejected accent stripe — product call, #2721 (2026-12-14).
- **A new match list uses `MatchRow` and `MatchRowSkeleton`**; a surface that needs something the row lacks adds
  it to the row.
- **The open game reuses the row's columns** (#2030): a scoreboard line draws the portrait, the spells and runes and
  the inventory through `MatchRowPortrait` (`size`, `championId` for the build-page link), `MatchRowSpellsRunes`
  and `MatchItemGrid`, so a game reads the same collapsed and open. The win/loss colours of the row and the detail
  come from one place, `utils/result-tone.ts`, which reads the `--color-result-win` / `--color-result-loss`
  tokens of `theme.css` (blue, red — #2730).

## A match list is drawn by one `MatchHistoryList` component (2026-10-13)

The day-grouped list around `MatchRow` — skeletons, empty state, day headings, pager — was pasted into the site's
profile, the app's profile, the app's dashboard and the player-scoped champion page, each with its own skeleton
count (5, 6 or 8) and its own empty-state wording, and `MatchDayHeading`, `MatchHistoryEmpty` and
`utils/match-history.ts` lived as web/desktop twins (#2024).

- **`match/MatchHistoryList.vue` in the shared layer draws the list**; the host passes the page of games, its
  loading flag, the pager numbers (`v-model:page`, `total`, `pageSize`) and the four statics, which the list waits
  on itself (non-empty, so a host coercing a pending read to `{}` still gets skeletons). The empty state never
  waits on them.
- **Headings and filters stay with the host** ("Match history", "Recent {champion} games", the role/champion
  filters, the dashboard's queue switch); the list is only what sits under them.
- **One skeleton count (6), one empty state with three cases** (not found, filtered, none), and one wording
  switch that is real: `own` — the app's dashboard lists the viewer's own client games, so it speaks to them.
- **Host controls on a row go through the list's scoped `actions` slot** (`#actions="{ match }"`), forwarded to
  `MatchRow`'s; the app's "Watch" is the one user.

## Every stat is written by one formatter (2026-10-13)

The shared helpers existed but were bypassed, and some figures had none: the KDA ratio was rounded to two decimals on
the match row and one on the leaderboard and in the app, a rate's move read `pt`, `pts` or nothing, percentages
and counts were written by hand in ~30 places, and a missing champion name was `Champion 950`, `#950` or
`Champion` depending on the surface (#2031).

- **KDA** — `shared/utils/kda.ts`: `formatKda` writes one game's line (`3.67 KDA`, or `Perfect` when deathless);
  `kdaRatio` / `formatKdaRatio` read a sample with deaths floored at one. Two decimals everywhere.
- **Signed differences** — `shared/utils/deltas.ts`: `formatSigned` (`+312`, `−1,204`, the typographic minus,
  no sign on a zero) and `formatPointDelta` for a move between two rates, always in percentage points written
  `pts` (`+3.1 pts`). Unit, sign and decimals are options, never a hand-written copy. A surface that arrows a move
  hides one that prints as zero at its precision (`pointDeltaRoundsToZero`): the champion banner showed `0.0 pts`
  with an up arrow (2026-12-14, #2724).
- **Percentages** `formatPercentage(OrDash)`, whole numbers by default since #2552 (`51%`, never `50.6%`; only `formatPercentageAdaptive` keeps a decimal, under 1%), **counts** `formatCount`, **clocks** `formatDuration` (`hours` for
  recordings), **champion names** `championDisplayName` (`Champion {id}`), and lookups by id through
  `useChampionsById`, never a linear `find`.
- **Positions** — `web/shared/utils/positions.ts` (site, app and admin) holds the order (`POSITIONS`, `positionIndex`, `compareByPosition`), the
  names (`positionLabel`; `short` gives the app's `Mid` / `Bot`) and the icons (`getPositionIconUrl`).

## Favorites beyond players: a key per shape, no matchups, the clip flag stays the library's (2026-10-20)

Favorites followed players only (`truemain:favorites:v1`, an array of players, #531). #2080 adds champions (with
their position) and, in the app, clips.

- **Champions go under a key of their own, `truemain:favorite-champions:v1`**, and the player list keeps its key
  and shape. A `v2` holding both would have to migrate `v1`, and every shipped build — an open tab during a
  deploy, an app not yet updated — reads `v1` as players and rewrites it whole on the next follow: the champions
  would read as unusable records and be written away. A separate key needs no migration; a build that does not
  know it never touches it.
- **Same rules as the player list**: `localStorage` only (no account sync before RSO), versioned key, every
  stored record untrusted on read (`resolveFavoriteChampion` is the one notion of a valid entry for reads and
  writes), newest first, de-duplicated (a champion once per position), **capped at 30**; the toggle declines a
  click past the cap rather than evict. No fetch per row: a row is drawn from the static champion list, and the
  position is its icon, not its name.
- **Matchups are not starrable.** The issue scoped them in; the product owner dropped them on review — a matchup
  is something you look up in a draft, not a page you come back to (2026-10-20).
- **A clip's favourite is the recording library's flag** (#1755), already persisted by the shell and set from the
  clip's player and its Recordings card; the Favorites page reads it (`FavoritesClips`, through the shared page's
  `extra` slot) instead of keeping a copy that would drift from it. "Clear all" therefore clears players and
  champions, never clips.
- **One star**: `FavoriteStar.vue` draws every star (filled when on), so the players, champions and clips on the
  page read the same.

## The directory and the tier list render on the server, and the HTML no longer prefetches the whole site (2026-11-03)

**The first HTML of `/champions` and `/champions/tierlist` holds the rows** (#2425): `useChampionDirectory`, the tier
list's fetch and `useChampionStaticList` now run during SSR, and neither page wraps its body in `<ClientOnly>`. They were
client-only since #149, whose mismatch came from a client-only fetch racing the render: awaited on the server and
hydrated from the payload, both sides render the same branch. The API answers these from the warmed cache, so SSR
costs them nothing. The rune and item icons stay client-only, the item map being far too large to inline
(`useStaticItems`), and their cells hold a placeholder until those lookups land. A first-load latch that reads a
watcher never settles during SSR, where no watcher runs, and bakes the skeleton into the HTML: `isInitialLoading` reads
the status as well.

**`build:manifest` drops the prefetch links.** Nuxt lists every lazy chunk as `<link rel="prefetch">` in every page's
HTML by default, so a visitor to `/about` downloaded the whole site, the charts' library included, which alone was
about 40% of a page's JS. **A `<NuxtLink>` preloads when it is about to be used, not as soon as it is on screen**
(`prefetchOn`, #2431): the navigation bar alone had every visitor download the other pages' chunks on landing, and a
hover leads the click by enough to fetch them. **Public assets are precompressed**
(`nitro.compressPublicAssets`, brotli and gzip at build time), and the edge's `encode` leaves them as they are.

Source: #2425, #149, #818.

## The pages everyone reads come from a cache the workers share (2026-11-03)

**Decision:** `server/utils/html-cache.ts` answers `/`, `/champions`, the tier list, a champion's page and `/truemains`
from a file per page, before anything renders them. Fresh for a minute; for an hour after that it is still served at
once while a background render replaces it. The warm-up renders every champion page before the site opens — #2431.

- **Why.** A render costs 100–450 ms of a worker's only thread, for HTML that is the same for every visitor, and a
  render per visit is what limits how many visitors a worker can take.
- **Why files.** The workers are separate processes and only a file reaches them all, so a page is rendered once for
  the three of them. Not on a volume: a page names its build's script files, so it must not outlive its build.
- **Not Nitro's `swr` route rule**, which the text pages use. Its store has no bound, so junk parameters would grow it
  without limit, and it caches a page whose fetch failed under its 200.
- **What keeps a visitor's or a moment's page from reaching the next visitor.** Nothing in these pages' server render
  reads a cookie or a visitor's header. A render with a failed fetch is not stored (`html-cache-guard.server.ts`, the
  rule of #1557). Neither is a page that set a cookie, nor one asked for on a host other than the site's, since a
  page prints its own address. A query parameter these pages do not read renders without being stored.
- **A render the process asks for itself goes past the cache, with the host and the protocol the edge would send.**
  Without them it would print `http://localhost` in its share links.
- **The warm-up's renders come from documentation addresses (RFC 5737), one per page**, so the API's per-client limit
  has no reason to apply: rendering every champion is a few thousand reads in under a minute from one container.

Source: #2431, #2425, #1557.

## Only a 404 is "not found": a remote read is one `RemoteRead` phase (2026-11-08)

**Decision:** a client read of one resource (the truemain profile, its matches, rank history and activity, a
known player, a match's detail) is one `RemoteRead<T>` value (`web/layers/common/app/utils/remote-read.ts`):
`waiting | cleared | loading(previous) | ready | notFound | error(previous)`. `useTruemainFetch` holds it; its
`isLoading` / `isInitialLoading` / `notFound` / `error` are read-only views of it. A request lets a failed
response throw (no `ignoreResponseError`), and only a thrown 404 becomes `notFound`; a 5xx, a 429 or a network
failure is an `error`, shown with `FetchErrorAlert`, and the last answer stays on screen beside it.
In the desktop app the shell rejects with a string (`TrueMain answered 404 …`, `api.rs`); its `useApiFetch` hands
the shared pages that rejection as the same ofetch-shaped error (`desktop/app/app/utils/shell-error.ts`).

- **Why.** With `ignoreResponseError` every failure resolved to an error body, failed the shape check and read as
  "not found": an API outage answered `/players/{slug}` with an "Unknown player" page *and an HTTP 404 to
  crawlers*, told a favorite's follower the player was "no longer tracked", and showed "Player not found" under a
  profile that had loaded. Four independent refs also let "loading" stick on after the name tag emptied, and let a
  previous not-found or error stand while the next request loaded.
- **Why the SSR status stays 200 on an error.** The edge answers a 503 with its own maintenance page
  (`compose.*.edge.yaml`), so the page says the failure itself; only a real 404 sets a 404, as
  `useTruemainPageIndexing` already did ("a 502 or a 429 is no verdict").
- **How to apply.** A new read of one resource uses `RemoteRead` and `isNotFoundError`; a host that receives an
  `error` renders it (`MatchHistoryList` takes an `error` prop, `MatchDetailState` an optional `error`). The
  panel-level phase for champion pages and directories is #2469.

Source: #2476, #2468, #2359, #2336.

## An explanation opens for touch and the keyboard, never on a mouse hover alone (2026-12-09)

**Decision:** a figure's detail and a game-entity card are Nuxt UI hover cards with `enable-touch` (`TapTooltip`;
the icons' `LazyTooltip`): pointer enter or keyboard focus opens one, a tap toggles it. A column header's or a stat
label's definition is an `InfoHint`, an `i-lucide-info` button opening a click popover, whose text is also the
button's `aria-describedby`. A native `title` is never the only explanation — #2726.

- **Why.** The UI audit of 2026-12-07 found the site's precision living in hover-only places: `UTooltip` never opens
  on a tap, the icons were not focusable, and a `title` only ever shows for a mouse. Decisions that put a figure "one
  gesture away" (#1469, #1346) held for a mouse only.
- **Hover card, not tooltip, for figures.** Reka's hover card opens on focus and, with `enable-touch`, toggles on a
  touch `pointerup`; the tooltip has no touch path. Its `pointerdown` already dismisses the open card as a press
  outside, so the second tap reopened it: `utils/tap-card.ts` keeps a press on the open card's own trigger inside.
  A hover card is not announced as a description, so a trigger that carries figures names them itself
  (`RateBadge`'s button label lists games, pick and win rate).
- **Click popover, not hover card, for definitions.** A definition can carry a link (the Score's to `/about`), and
  only a click popover moves focus into its content.
- **Focusable icons are opt-in** (`focusable` on the five `GameTooltip/*Icon`): on the champion page's build tree,
  core block and variations; never inside a link, a row or a tab that is itself the control, where a second stop
  inside the first is noise.

## One stop per control group, and a list says what a filter changed (2026-12-10)

**Decision:** a single choice among a handful of options is a `URadioGroup` — the `RolePicker` strip keeps its
look (the radio hidden, its label the visible segment) and becomes "Position, radio group", one Tab stop whose
arrows move the choice. A long band of marks that is one control, the champion page's matchup spread, gets a
roving tabindex (`utils/roving-index.ts`: arrows in axis order, stopping at the ends, Home / End). A list whose
filters, sort or pager rewrite it in place carries a `role="status"` line naming the result, mounted for the
page's life — #2752.

- **Why a radio group, not `aria-pressed` buttons.** Toggle buttons said "pressed" per button but never which lane
  was chosen as a group, and cost six stops. Reka's radio group (through Nuxt UI) brings the semantics and the arrow
  keys; the desktop kit's multiple choice keeps toggle buttons, since several can be on. A radio checks on arrow
  focus, so each arrow press is a filter change — the native radio behaviour, kept.
- **Why hand-rolled roving for the spread.** No Nuxt UI component lays out absolutely positioned links; the band
  used to cost some forty Tab stops before the synergies. The handler is a delegated `keydown` on the strip, so the
  marks stay plain links (or `role="img"` where no link applies).
- **Why the status line stays mounted.** A live region inserted together with its text is not read; the tier list's
  line sits outside its skeleton branch for that reason. The route announcer covers path changes; query-only
  navigations had nothing.

## Below-the-fold panels load when scrolled to, and the site reads only the statics it shows (2026-12-26)

**Decision:** a `hydrate-on-visible` panel fed by `useLazyHydrationSnapshot` swaps in its live props on the lazy
component's own `@hydrated` event. The boot prefetch (`static-prefetch.client.ts`) warms the champion list alone,
nothing keyed by patch. The site's `/api/static/items` serves the items that can appear on Summoner's Rift — sold
there, or sold nowhere (granted quest and companion upgrades) — while the desktop app keeps its own every-mode
catalogue — #2930.

- **Why `@hydrated`.** A `@vue:mounted` hook sits on Nuxt's wrapper, which mounts with the page. The reveal then
  updated the child before its lazy hydration ran, so Vue gave up on deferring it: the charting bundle (about
  400 KB of JS) downloaded on every champion page load, panels in view or not.
- **Why no patch-keyed warm-up.** The rune tree warmed under its unresolved-patch key was never read: every page
  showing a rune tree asks for the patch it resolved, so each visit paid for the tree twice.
- **Why Rift-only items.** Only ranked solo/duo games are stored (`product-mains.md`, #680), and the
  ARAM, Arena and other-mode variants were nearly half of `item.json`. Filtering in the site's handler, not in the
  shared `toStaticItems`, leaves the desktop app's catalogue whole.


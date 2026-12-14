import { randomBytes } from 'node:crypto'
import { fileURLToPath } from 'node:url'
import { addServerHandler, defineNuxtModule } from '@nuxt/kit'
import { IPX_CACHE_SECONDS, IPX_ROUTE_BASE, IPX_SOURCE_DOMAINS } from './shared/utils/ipx'
import { SITE_PAGES, sitePageGlob, type SitePage } from './shared/utils/site-pages'

// The sitemap families and route rules derive from the site's page catalogue.
const sitemapGlobs = (family: SitePage['sitemap']) =>
  SITE_PAGES.filter(page => page.sitemap === family).map(page => sitePageGlob(page.path))
const DYNAMIC_SITEMAP_FAMILIES = ['champions', 'players', 'truemains'] as const

// The static Inter cuts the share cards render with (see `ogImage` below):
// latin only, the weights `app/components/OgImage/*` set. From @fontsource/inter
// (Google Fonts' Inter, SIL Open Font License 1.1, licence beside the files).
const OG_IMAGE_FONTS = [400, 600, 700].map((weight) => {
  const src = `/fonts/og/inter-latin-${weight}-normal.woff`
  return { family: 'Inter', weight, style: 'normal', src, satoriSrc: src }
})

// Claims `/_ipx/**` before @nuxt/image sets up its own handler: the module
// steps aside when `nuxt.options.serverHandlers` already has the route
// (`hasUserProvidedIPX`), so the rest of the module stays in place while
// server/handlers/ipx-cached.ts adds the response cache IPX lacks. A module
// rather than `nitro.handlers`, because only this form also applies to
// `nuxt dev`.
const cachedIpxHandler = defineNuxtModule({
  meta: { name: 'truemain-cached-ipx' },
  setup() {
    addServerHandler({
      route: `${IPX_ROUTE_BASE}/**`,
      handler: fileURLToPath(new URL('./server/handlers/ipx-cached.ts', import.meta.url)),
    })
  },
})

export default defineNuxtConfig({
  // `cachedIpxHandler` must come before `@nuxt/image` so the route is already
  // registered when the module decides whether to install its own.
  modules: [cachedIpxHandler, '@nuxt/ui', '@nuxt/image', '@nuxt/fonts', 'nuxt-charts', '@nuxtjs/seo', '@nuxt/scripts', '@nuxt/eslint'],
  // Canonical site identity for SEO (canonical links, sitemap, robots, OG/
  // schema.org defaults). `url` is the production default; override per
  // environment with `NUXT_PUBLIC_SITE_URL` (nuxt-site-config reads it
  // automatically) so preview/staging deploys don't advertise the prod host.
  site: {
    url: 'https://truemain.lol',
    name: 'TrueMain',
    description: 'League of Legends champion builds, runes and skill orders from true main players.',
    // seo-utils appends `%separator %siteName` to every page title — pages
    // must NOT hardcode the brand themselves or it shows up twice in search
    // results. `·` matches the separator style used inside compound titles.
    separator: '·',
  },
  // The brand entity: `identity` emits an `Organization` node and makes the
  // `WebSite` node carry it as `publisher`, so every page links to the brand.
  // The `WebSite` node's `alternateName` is set in `app.vue`.
  //
  // `sameAs` lists only profiles TrueMain owns. A guessed URL is worse than an
  // absent one: it points the entity graph at an account someone else controls.
  schemaOrg: {
    identity: {
      type: 'Organization',
      name: 'TrueMain',
      // No `url` — the module resolves it from `site.url` above, which
      // `NUXT_PUBLIC_SITE_URL` overrides per environment. Repeating the prod
      // host here would make preprod's Organization node advertise prod, the
      // one thing that override exists to prevent.
      // Square and explicitly sized — see the comment in the file itself.
      logo: '/brand/truemain-logo.svg',
      description: 'League of Legends champion builds, runes and skill orders computed from the games of players who actually main the champion.',
      sameAs: ['https://github.com/ilyanfraimbault/TrueMain'],
    },
  },
  sitemap: {
    // Pages no sitemap lists (`shared/utils/site-pages.ts` says why for each),
    // plus `/dev/*`, which the production build strips (hook below). Applies to
    // every sitemap below.
    exclude: ['/dev/**', ...sitemapGlobs(null)],
    // An index (`/sitemap_index.xml`, which `/sitemap.xml` redirects to) over
    // one sitemap per page family, so Search Console reports what it read and
    // indexed family by family. Static pages are auto-discovered from the
    // file-based routes; champions, known players and the top truemain profiles
    // come from one cached endpoint (server/routes/__sitemap__/urls.ts), split
    sitemaps: {
      pages: { includeAppSources: true, exclude: DYNAMIC_SITEMAP_FAMILIES.flatMap(sitemapGlobs) },
      ...Object.fromEntries(DYNAMIC_SITEMAP_FAMILIES.map(family =>
        [family, { sources: ['/__sitemap__/urls'], include: sitemapGlobs(family) }])),
    },
  },
  // On-demand social-share artwork (app/components/OgImage/*.satori.vue). The
  // renderer costs build weight and server time, so the setup stays narrow:
  //   - only the pages that have a card call `defineOgImage()`; every other
  //     page keeps the plain og:title/og:description seo-utils derives;
  //   - the `.satori.vue` suffix pins the renderer to Satori + resvg (explicit
  //     deps). No `.browser.vue` component exists, so playwright and a
  //     headless Chromium are never pulled into the image;
  //   - rendering happens in the web container, which shares its host with the
  //     rest of the stack, so every render is cached.
  // Fonts: Satori reads neither WOFF2 nor variable fonts, so the cards get
  // static latin cuts of Inter, committed under `public/fonts/og/` and handed
  // to the module by the `nitro:config` hook below. Each render loads them
  // with an internal request, and nothing is downloaded at build time.
  ogImage: {
    // 1 h, mirroring the app-wide cache TTL (utils/static-cache.ts and the
    // server `defineCachedEventHandler`s): a burst of unfurls costs one render,
    // and a card is never more than an hour behind the page it was shared from.
    cacheMaxAgeSeconds: 60 * 60,
    security: {
      // The module's 15 s default is shorter than a cold champion card, whose
      // island waits on a `GET /champions` slice nothing else keeps warm. A
      // timeout answers 408 and caches nothing, so the next unfurl starts from
      // zero again. It is a ceiling, not a cost: a warm render answers from the
      // cache. The same value bounds the island fetch and the renderer hooks.
      renderTimeout: 30_000,
    },
    defaults: {
      // Discord/X render 2:1 previews; 1200×630 is the size both crop to
      // without letterboxing.
      width: 1200,
      height: 630,
    },
  },
  // Namespace upstream nuxt-charts components under `Nc*` so our own
  // wrappers (e.g. `components/charts/LineChart.vue` → `<ChartsLineChart>`)
  // can use the upstream chart in their template without colliding with
  // their own auto-resolved name.
  nuxtChartsLegacy: {
    prefix: 'Nc',
  },
  app: {
    head: {
      // The app is dark-only. Nuxt UI keys its own theme off the `.dark` class,
      // and the surface ladder in theme.css is written to out-specify it either
      // way, but pinning the class server-side means the very first painted
      // frame is already dark — without it the document flashes Nuxt UI's light
      // defaults until @nuxtjs/color-mode's script runs.
      htmlAttrs: { class: 'dark' },
      link: [
        // .ico first as the universal fallback; SVG last so browsers that
        // support it (all modern ones) pick the crisp vector M-check mark.
        { rel: 'icon', href: '/favicon.ico', sizes: 'any' },
        { rel: 'icon', type: 'image/svg+xml', href: '/favicon.svg' },
      ],
    },
    // Page transitions; the motion itself is in main.css. A Vue `<Transition>`
    // around the page's `<Suspense>`, not the View Transitions API: it only
    // starts once the destination has resolved its awaited data, so the
    // outgoing page and the loading bar stay live during the wait, where a view
    // transition freezes the whole frame until `page:finish`. No
    // `mode: 'out-in'`: a navigation during its leave leaves a blank page for
    // good — main.css makes the leave instant instead.
    pageTransition: { name: 'page' },
  },
  // `~/…`, not a root-relative `./app/…`: in dev the relative form resolves
  // against the build dir (`.nuxt/`) and the stylesheet is not found. The alias
  // resolves off srcDir in both modes.
  css: ['~/assets/css/main.css'],
  // Registers Nuxt UI's `Prose*` components without @nuxt/content:
  // the text pages (/about, /privacy, /terms) are written with them, so their
  // typography is themed once under `ui.prose` in `app.config.ts`.
  ui: {
    prose: true,
    // Without it Nuxt UI hands Tailwind the theme of *every* component it ships
    // as a source, used or not, and all their utilities land in the stylesheet
    // every page downloads. Detection scans the layers' `app/` dirs for `U*`
    // names (templates and scripts) and keeps only those themes plus their
    // dependencies. Its one blind spot is a Nuxt UI component chosen at runtime
    // from a string — list such a component here (`['Modal']`) instead of `true`.
    experimental: {
      componentDetection: true,
    },
  },
  hooks: {
    // Nuxt UI registers the `Prose*` components as *global*, which is what MDC
    // needs to resolve them by name at runtime — and which puts one lazy
    // registration per component in the entry script of every page. Nothing
    // here renders MDC: the pages name the components in their templates, so
    // plain auto-imports resolve them at compile time and only the pages that
    // use them pay for them.
    'components:extend'(components) {
      for (const component of components) {
        if (component.pascalName.startsWith('Prose')) {
          component.global = false
        }
      }
    },
    // No `<link rel="prefetch">` for every lazy chunk in every page's HTML: Nuxt lists them
    // all by default, so a visitor to one page downloads the whole site ahead of what the
    // page needs. A `<NuxtLink>` about to be used still preloads where it leads.
    'build:manifest'(manifest) {
      for (const chunk of Object.values(manifest)) {
        chunk.prefetch = false
        chunk.dynamicImports = []
      }
    },
    // @nuxt/scripts registers its first-party proxy (`/_scripts/p/**`) on every
    // server build, configured or not. Nothing here proxies a script (Umami is
    // loaded from our own instance, unbundled), so the route is dropped.
    //
    // nuxt-og-image builds the cards' font list (`#og-image/fonts`) from what
    // @nuxt/fonts emits: here, variable WOFF2 that Satori cannot read, so left
    // alone it would download static stand-ins from Google at build time and
    // fall back to its bundled Inter 400/700 when that fails, setting every
    // `fontWeight: 600` in the wrong weight. The list is replaced with the
    // committed files instead.
    'nitro:config'(config) {
      config.handlers = config.handlers?.filter(handler => handler?.route !== '/_scripts/p/**')
      config.virtual = {
        ...config.virtual,
        '#og-image/fonts': `const fonts = ${JSON.stringify(OG_IMAGE_FONTS)}\nexport default fonts\nexport function getFonts() { return fonts }`,
      }
    },
  },
  experimental: {
    // Inline the payload in the HTML of the first render and keep
    // `_payload.json` for client-side navigation only. It only ever applies to
    // the `swr` text pages below — Nuxt extracts payloads at runtime for cached
    // routes alone; every other page always inlines. It is Nuxt 5's default.
    payloadExtraction: 'client',
    // A link preloads where it leads when it is about to be used, not as soon as it is on
    // screen, so a page does not download the chunks of every page it links to on landing.
    defaults: {
      nuxtLink: {
        prefetchOn: { visibility: false, interaction: true },
      },
    },
  },
  compatibilityDate: '2026-05-15',
  devtools: { enabled: true },
  // Dark-only, with no colour-mode toggle. The module stays installed because
  // @nuxt/ui depends on it, and it has no "forced" switch — `preference` is
  // only a *default*, so a stored `nuxt-color-mode=light` would win over it.
  // A storage key nothing ever writes (no toggle exists) makes every visit fall
  // through to the preference (dark, set by `layers/common`).
  colorMode: {
    storageKey: 'truemain-color-mode',
  },
  image: {
    // Allow-list for the ipx provider's URL generation. The storage options
    // themselves live in server/handlers/ipx-cached.ts, which owns `/_ipx/**`.
    domains: IPX_SOURCE_DOMAINS,
  },
  nitro: {
    // One worker per useful core behind the same port; see docs/ci.md.
    preset: 'node-cluster',
    // Compressed once, at the highest level, at build time rather than per request at the
    // edge's default: a page's JS is what its visitor waits longest for.
    compressPublicAssets: { brotli: true, gzip: true },
    // Satori shapes text with harfbuzzjs, which loads `hb.wasm` from a path it
    // computes at runtime. Nitro's dependency trace only follows static
    // imports, so without this the `.wasm` is missing from the server output
    // and every `/_og/**` render fails. It is the only asset in the OG chain
    // loaded that way, hence one entry and not a pattern.
    externals: {
      traceInclude: [fileURLToPath(import.meta.resolve('harfbuzzjs/hb.wasm'))],
    },
  },
  routeRules: {
    // IPX responses are deterministic per (source URL, modifiers) — safe to
    // mark immutable and cache for a week in shared/private caches. Note this
    // is the *browser* cache; the server-side one is in the handler.
    [`${IPX_ROUTE_BASE}/**`]: {
      headers: {
        'cache-control': `public, max-age=${IPX_CACHE_SECONDS}, immutable`,
      },
    },
    // Pages served stale-while-revalidate (`shared/utils/site-pages.ts`).
    ...Object.fromEntries(SITE_PAGES.flatMap(page => page.swrSeconds ? [[page.path, { swr: page.swrSeconds }]] : [])),
  },
  runtimeConfig: {
    // Signs the share-card URLs (nuxt-og-image derives its key from it). A fresh
    // one per build unless NUXT_APP_SECRET overrides it; without it every card
    // is a 500.
    appSecret: randomBytes(32).toString('hex'),
    apiBaseUrl: process.env.NUXT_API_BASE_URL
      ?? 'http://localhost:5008',
    // Server-only key for the API's `POST /internal/logs`, from
    // NUXT_LOG_INGEST_KEY. Empty keeps error forwarding off
    // (`layers/nitro/server/plugins/log-forwarding.ts`).
    logIngestKey: '',
    // Which desktop app builds the site offers, from NUXT_DESKTOP_CHANNEL:
    // `stable` serves only a release promoted by hand, `beta` (preprod) the newest
    // build too. See server/utils/desktop-release.ts.
    desktopChannel: 'stable',
    // Warm this worker before the edge opens the site, from NUXT_WARMUP_ENABLED.
    // Past the budget the site opens anyway. It has to leave the API's own budget
    // (`ChampionWarmup:ReadyBudgetSeconds`) room, since web waits for the API first.
    warmupEnabled: false,
    warmupBudgetSeconds: 480,
    // Where the processed images outlive a deploy, from NUXT_IPX_CACHE_DIR. Empty keeps
    // them in memory only (`server/utils/ipx-disk-store.ts`).
    ipxCacheDir: '',
    // Serve the pages everyone reads from a cache the workers share, from NUXT_HTML_CACHE_ENABLED
    // (`server/utils/html-cache.ts`).
    htmlCacheEnabled: false,
    public: {
      // Which deployed environment this container is (`preprod` / `production`)
      // and the build running in it (a prerelease version on preprod, the
      // release tag in prod). Both are read at *runtime* from
      // NUXT_PUBLIC_APP_ENV / NUXT_PUBLIC_APP_VERSION rather than baked in at
      // image build time, so one image can be promoted and no Docker layer is
      // invalidated by a version that changes every merge. Empty locally, which
      // hides the footer label in dev (see app/utils/app-version.ts).
      appEnv: '',
      appVersion: '',
      // Self-hosted Umami analytics (app/plugins/umami.client.ts). Both must
      // be set (NUXT_PUBLIC_UMAMI_HOST / NUXT_PUBLIC_UMAMI_WEBSITE_ID) for the
      // tracker to load — dev and preview environments leave them empty, so
      // no tracking script ships there.
      umami: {
        host: '',
        websiteId: '',
      },
    },
  },
  // Development-only: the backend mock's one mount (`server/dev/api-mock-handler.ts`,
  // opted into with NUXT_DEV_MOCK_API=1), so no fixture is ever part of a build.
  $development: {
    nitro: {
      handlers: [{ route: '/api', middleware: true, handler: '~~/server/dev/api-mock-handler.ts' }],
    },
  },
  // Production-only overrides. `$production` applies on `nuxt build` and is
  // skipped under `nuxt dev`, so the dev playground stays available locally.
  $production: {
    hooks: {
      // Drop the `/dev/*` playground pages from the build entirely — they
      // exercise components with mock data and must never reach end users.
      'pages:extend'(pages) {
        const stripDev = (list: typeof pages) => {
          for (let i = list.length - 1; i >= 0; i--) {
            const page = list[i]!
            if (page.path === '/dev' || page.path.startsWith('/dev/')) {
              list.splice(i, 1)
            }
            else if (page.children?.length) {
              stripDev(page.children)
            }
          }
        }
        stripDev(pages)
      },
    },
  },
})

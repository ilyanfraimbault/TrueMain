// https://nuxt.com/docs/api/configuration/nuxt-config
import { fileURLToPath } from 'node:url'
import { VENDORED_FONT_FAMILIES, vendoredFontProvider } from '../web/layers/common/fonts'

// DDragon/CommunityDragon icons are content-addressed per (patch, asset), so
// once IPX has processed a URL the resulting bytes never change. The admin
// dashboard maps championId → name/icon via the same upstream sources as
// `web/`, so cache aggressively to avoid re-fetching on every navigation.
const IPX_IMAGE_CACHE_SECONDS = 60 * 60 * 24 * 7 // 7 days

export default defineNuxtConfig({
  // The server code this app shares with the public site — the proxy guards,
  // the ops-log forwarder, the Data Dragon patch resolution and the champion
  // list (`web/layers/nitro/README.md`). The Docker build copies it in
  // from the `web` build context (`Dockerfile`).
  extends: ['../web/layers/nitro'],
  // The site's Data Dragon helpers and static types (`shared/utils/ddragon.ts`,
  // `shared/types/static-data.ts`), read from the site's copy rather than kept
  // twice. Copied into the image beside the layer.
  alias: {
    '#site-shared': fileURLToPath(new URL('../web/shared', import.meta.url)),
  },
  // Inter and Geist Mono, from the files the site commits rather than a copy or
  // a font CDN: the same repo-local provider as `web/layers/common`
  // (`fonts.ts`), every remote provider off so no build reaches for the
  // network. Nuxt UI installs @nuxt/fonts; this is its configuration. The
  // files are served at `/fonts/*` by `nitro.publicAssets` below, both copied
  // into the image beside the nitro layer (`Dockerfile`).
  fonts: {
    providers: {
      vendored: vendoredFontProvider,
      google: false,
      googleicons: false,
      bunny: false,
      fontshare: false,
      fontsource: false,
      adobe: false,
      npm: false,
    },
    priority: ['vendored'],
    families: VENDORED_FONT_FAMILIES.map(name => ({ name, provider: 'vendored' })),
  },
  nitro: {
    publicAssets: [
      {
        dir: fileURLToPath(new URL('../web/layers/common/public/fonts', import.meta.url)),
        baseURL: '/fonts',
      },
    ],
  },
  modules: [
    '@nuxt/ui',
    '@nuxt/image',
    'nuxt-charts',
    '@vueuse/nuxt',
    'nuxt-auth-utils',
    '@nuxt/eslint',
  ],
  // Namespace upstream nuxt-charts components under `Nc*` (same convention as
  // `web/`) so app-level chart wrappers can embed the upstream chart without
  // colliding with their own auto-resolved name.
  nuxtChartsLegacy: {
    prefix: 'Nc',
  },
  css: ['~/assets/css/main.css'],
  compatibilityDate: '2026-06-09',
  // Auth-gated internal tool with no SEO need: render as a client-side SPA.
  // Client-only data fetches and the chart ResizeObserver have no stable server
  // DOM to hydrate against, so SSR would only add hydration mismatches. Nitro
  // still serves the /api/* proxy + auth routes.
  ssr: false,
  devtools: { enabled: true },
  experimental: {
    // Keep a read's payload once its last panel unmounts, so a return to the page
    // draws it at once while it revalidates (`useOps`). Nuxt purges it by default
    // to bound memory; here the session bounds it, since the cache is emptied when
    // the session ends (`plugins/session-data.client.ts`) and a reload starts empty.
    purgeCachedData: false,
  },
  // An unresolved `<Component>` renders as an empty custom element with only a
  // runtime warning; make `nuxt typecheck` fail on it instead.
  typescript: {
    tsConfig: { vueCompilerOptions: { checkUnknownComponents: true } },
  },
  // Dark-only, like the site (#2721): no toggle exists. `preference` is only a
  // default and the module has no "forced" switch, so a stored
  // `nuxt-color-mode=light` from the old toggle would still win; a storage key
  // nothing ever writes makes every visit fall through to dark.
  colorMode: {
    preference: 'dark',
    fallback: 'dark',
    storageKey: 'truemain-admin-color-mode',
  },
  // With `ssr: false`, @nuxt/icon defaults to fetching icons from the public
  // Iconify API, which prod's CSP (`connect-src 'self'`) blocks. Bundle the
  // statically used icons into the client and serve any other one from Nitro's
  // own `/api/_nuxt_icon` endpoint instead.
  icon: {
    provider: 'server',
    fallbackToApi: false,
    serverBundle: { collections: ['lucide'] },
    clientBundle: { scan: true },
  },
  image: {
    domains: ['ddragon.leagueoflegends.com', 'raw.communitydragon.org'],
    providers: {
      ipx: {
        options: {
          http: {
            maxAge: IPX_IMAGE_CACHE_SECONDS,
            ignoreCacheControl: true,
          },
        },
      },
    },
  },
  routeRules: {
    // IPX responses are deterministic per (source URL, modifiers) — safe to
    // mark immutable and cache for a week in shared/private caches.
    '/_ipx/**': {
      headers: {
        'cache-control': `public, max-age=${IPX_IMAGE_CACHE_SECONDS}, immutable`,
      },
    },
  },
  // Literal defaults only: Nuxt overrides each key at runtime from its `NUXT_*`
  // variable (`NUXT_OPS_KEY` → `opsKey`, `NUXT_PUBLIC_SITE_URL` → `public.siteUrl`),
  // so nothing read at build time is baked into the image.
  runtimeConfig: {
    // Server-side base URL for the backend ops API. The ops proxy
    // (`server/api/ops/[...path].ts`) prefixes `/ops` and injects the
    // `X-Ops-Key` header so the key never reaches the browser.
    opsApiBaseUrl: 'http://localhost:5008',
    opsKey: '',
    // Key for the API's `POST /internal/logs`, distinct from the ops key.
    // Empty keeps error forwarding off (`web/layers/nitro`'s log-forwarding plugin).
    logIngestKey: '',
    // TCP port the edge proxy streams its error log to, relayed to the
    // ops logs under process `Edge`. Empty keeps the relay off
    // (`server/plugins/edge-error-relay.ts`); it needs `logIngestKey` too.
    edgeLogPort: '',
    // Single-operator credentials checked by the login endpoint. Both default
    // to `truemain` for local dev; override per environment.
    adminUsername: 'truemain',
    adminPassword: 'truemain',
    // When true, the login throttle reads the client IP from `X-Forwarded-For`
    // (set by a trusted TLS-terminating proxy that overwrites it — Caddy in
    // prod, the edge Caddy on preprod's :3002). Leave false wherever the app is
    // reached directly (local dev), since `X-Forwarded-For` is then
    // attacker-controlled. Set via NUXT_TRUST_PROXY.
    trustProxy: false,
    // `session.password` is read by nuxt-auth-utils from NUXT_SESSION_PASSWORD
    // (>= 32 chars). Declared so a misconfigured env surfaces clearly.
    session: {
      password: '',
      // Drives the session cookie `Secure` attribute. Browsers reject a
      // `Secure` cookie over plain HTTP, so it defaults to false for
      // plain-HTTP deployments (dev, and preprod's :3002). In prod the admin sits
      // behind Caddy (TLS) which sets NUXT_SESSION_COOKIE_SECURE=true, so the
      // cookie is `Secure` over HTTPS.
      cookie: { secure: false },
    },
    public: {
      // Self-hosted Umami analytics instance embedded by the Analytics page.
      // `umamiUrl` is the Umami app URL, used for the "Open in Umami"
      // link and as the iframe fallback; `umamiShareUrl` is a public
      // share-link dashboard that embeds without an Umami login inside the
      // iframe. Both empty (dev default) → the page shows a setup notice.
      umamiUrl: '',
      umamiShareUrl: '',
      // Origin of the public site this admin's data feeds, for the "Open
      // on the site" buttons (`SiteLink.vue`). Empty (dev default) hides them.
      siteUrl: '',
    },
  },
})

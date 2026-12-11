import type { RuneTreeResponse, StaticItemData, StaticPerkData, StaticPerkStyleData, StaticSummonerSpellData } from '#shared/types/static-data'

/** How a static lookup is fetched — the subset of `useAsyncData`'s options these reads vary on. */
export interface StaticFetchOptions<T> {
  /** The request's query, read when the handler runs. */
  query?: () => Record<string, string>
  /** `false` defers the first fetch to the caller's `execute()`. */
  immediate?: boolean
  /**
   * Run the fetch during SSR so the payload is present at hydration (#818). Defaults to
   * Nuxt's own (on); the patch-keyed lookups in `useBuildAssets` default it off.
   */
  server?: boolean
  default?: () => T
}

/**
 * One static lookup (`/api/static/*`): fetched under `key`, stamped
 * (`markStaticFetched`) once it lands, and reused across navigations for the hour
 * the server caches it (`getStaticCachedData`), so every page asking the same
 * question dedupes against one Nuxt entry. The key is read before the round trip,
 * so a key that changes mid-flight cannot stamp an entry nothing reads back.
 *
 * Every static composable goes through this, and the boot prefetch
 * (`plugins/static-prefetch.client.ts`) calls those composables rather than
 * writing the payload itself, so the warmed key is the read one by construction
 * (#1231). A reactive `key` refetches when it changes. It lives here, not in a file
 * of its own, because its `endpoint` is the one variable path the desktop app's
 * route-table test knows this file for (`desktop/app/tests/api-routes.test.ts`).
 */
export function useStaticFetch<T>(
  key: string | (() => string),
  endpoint: string | (() => string),
  options: StaticFetchOptions<T> = {},
) {
  const nuxtApp = useNuxtApp()
  const apiFetch = useApiFetch()

  return useLazyAsyncData<T>(
    () => toValue(key),
    async (_nuxtApp, { signal }) => {
      const fetchedKey = toValue(key)
      const data = await apiFetch<T>(toValue(endpoint), { query: options.query?.(), signal })
      markStaticFetched(fetchedKey, nuxtApp)
      return data
    },
    {
      immediate: options.immediate,
      server: options.server,
      default: options.default,
      getCachedData: cacheKey => getStaticCachedData(cacheKey, nuxtApp),
    },
  )
}

/**
 * Turns build ids (keystone / secondary style / first item) into the icon
 * objects the `GameTooltip*` components render, given an already-fetched rune
 * tree + item map. The shared primitive: {@link useBuildAssets} uses it after
 * fetching, and the components that receive those maps as props (LeaderboardRow,
 * the homepage teaser) use it directly — so every call site resolves ids the
 * exact same way without copy-pasting the three lookups.
 */
export function useBuildResolvers(
  runeTree: MaybeRefOrGetter<RuneTreeResponse | null | undefined>,
  itemsMap: MaybeRefOrGetter<Record<number, StaticItemData> | undefined>,
) {
  function perk(id: number | null | undefined): StaticPerkData | null {
    return id != null ? toValue(runeTree)?.perks?.[id] ?? null : null
  }
  function perkStyle(id: number | null | undefined): StaticPerkStyleData | null {
    return id != null ? toValue(runeTree)?.perkStyles?.[id] ?? null : null
  }
  function item(id: number | null | undefined): StaticItemData | null {
    return id != null ? toValue(itemsMap)?.[id] ?? null : null
  }
  return { perk, perkStyle, item }
}

/** Key prefix of the rune-tree lookup. */
export const RUNE_TREE_KEY_PREFIX = 'rune-tree'

/** Key segment standing in for a patch that hasn't resolved yet. */
export const UNRESOLVED_PATCH_KEY_SEGMENT = 'latest'

/**
 * Canonical cache key of a patch-keyed static lookup: `{prefix}-{patch}`, with
 * {@link UNRESOLVED_PATCH_KEY_SEGMENT} standing in for a patch nobody has
 * resolved yet.
 *
 * Built in one place because the boot prefetch warms these entries before any
 * page mounts, and has to warm the exact key the pages read. The two diverged
 * silently once (#1231): the plugin kept writing `rune-tree` after the
 * composable's key gained its `-{patch}` suffix, so the warm-up was dead weight
 * and every page refetched the tree anyway. The plugin now calls the
 * composables themselves.
 */
export function staticFetchKey(
  keyPrefix: string,
  patch?: string | null,
  unresolvedKeySegment: string = UNRESOLVED_PATCH_KEY_SEGMENT,
): string {
  return `${keyPrefix}-${patch || unresolvedKeySegment}`
}

interface PatchStaticFetchOptions {
  /**
   * Defer the first fetch until the caller triggers `execute` (used by the
   * champion list, which waits for the patch to resolve so it doesn't issue
   * a redundant `latest` round trip and immediately refetch under the
   * resolved patch key).
   */
  immediate?: boolean
  /**
   * Key segment used while the patch is still unresolved. Defaults to
   * `latest` — pair a different segment with `immediate: false` when the
   * unresolved key must never collide with a real `latest` payload.
   */
  unresolvedKeySegment?: string
  /**
   * Run the fetch during SSR so the payload is present at hydration instead of
   * only after a post-hydration client round trip (issue #818 — the static
   * maps were the last thing gating the build breakdown behind
   * SSR → hydration → client fetch). Defaults to `false` to preserve the
   * historical client-only behaviour; opt in per lookup where the SSR payload
   * cost is worth the earlier paint. See the size trade-off below the
   * `useStaticItems` factory. The endpoints are 1h `defineCachedFunction`s, so
   * an SSR fetch is a Nitro cache hit rather than an extra upstream round trip.
   */
  server?: boolean
}

/**
 * The patch-keyed static lookups below: `useStaticFetch` under a canonical
 * `{prefix}-{patch}` key, the patch sent as `?patch=` once it is known.
 *
 * `options.server` decides whether the fetch also runs during SSR. When it
 * does, `useLazyAsyncData` serialises the result into the Nuxt payload and the
 * client hydrates from it (no post-hydration round trip); the
 * `getStaticCachedData` server guard still forces the handler to run on the
 * server rather than short-circuiting on a cache value, so the SSR render and
 * the client's initial hydration always agree on the payload. Subsequent
 * client-side remounts keep deduping through the TTL cache exactly as before.
 */
function usePatchStaticFetch<T>(
  keyPrefix: string,
  endpoint: string,
  patch: MaybeRefOrGetter<string | null | undefined>,
  options: PatchStaticFetchOptions = {},
) {
  const patchRef = computed(() => toValue(patch) || null)
  return useStaticFetch<T>(
    () => staticFetchKey(keyPrefix, patchRef.value, options.unresolvedKeySegment),
    endpoint,
    {
      query: (): Record<string, string> => (patchRef.value ? { patch: patchRef.value } : {}),
      immediate: options.immediate,
      server: options.server ?? false,
    },
  )
}

/**
 * Static rune tree for a patch, keyed `rune-tree-{patch}`. SSR-rendered by
 * default: the tree is small and feeds the keystone / secondary-rune icons in
 * the build breakdown, so having it in the payload at hydration removes one of
 * the client round trips gating that content (issue #818). Callers can still
 * override via `options` — the champion detail page defers it with
 * `{ immediate: false }` to avoid the unresolved-patch double fetch (issue #817).
 */
export function useStaticRuneTree(
  patch: MaybeRefOrGetter<string | null | undefined>,
  options: PatchStaticFetchOptions = {},
) {
  return usePatchStaticFetch<RuneTreeResponse>(RUNE_TREE_KEY_PREFIX, '/static/rune-tree', patch, { server: true, ...options })
}

/**
 * Static item map for a patch, keyed `static-items-{patch}`.
 *
 * Client-only by default (`server: false`), deliberately unlike the rune /
 * summoner maps: this payload carries every item's full `description` /
 * `plaintext` (for the hover tooltips), which makes it ~373 KiB (the figure
 * measured in #818) — the rune tree and summoner map are a fraction of that.
 * SSR-ing it would inline that blob into the HTML of every page that renders a
 * build,
 * including the homepage teaser and the truemains leaderboard (both via
 * `useBuildAssets`), for a below-the-fold benefit there. Callers where the
 * earlier paint is worth the payload can opt in with `{ server: true }`.
 */
export function useStaticItems(
  patch: MaybeRefOrGetter<string | null | undefined>,
  options: PatchStaticFetchOptions = {},
) {
  return usePatchStaticFetch<Record<number, StaticItemData>>('static-items', '/static/items', patch, options)
}

/**
 * Static summoner-spell map for a patch, keyed `static-summoners-{patch}`.
 * SSR-rendered by default: only ~18 entries, so the payload cost is negligible
 * and the summoner-spell icons render straight from the hydration payload
 * (issue #818). Callers can override via `options` — the champion detail page
 * defers it with `{ immediate: false }` (issue #817).
 */
export function useStaticSummonerSpells(
  patch: MaybeRefOrGetter<string | null | undefined>,
  options: PatchStaticFetchOptions = {},
) {
  return usePatchStaticFetch<Record<number, StaticSummonerSpellData>>('static-summoners', '/static/summoner-spells', patch, { server: true, ...options })
}

/**
 * Fetches the static rune tree + item map for a patch and exposes resolvers
 * that turn build ids (keystone / secondary style / first item) into the icon
 * objects the `GameTooltip*` components render. Client-only and TTL-cached the
 * same way as the other static lookups, so it piggybacks on whatever the
 * champion list already warmed.
 *
 * Shared by the truemains leaderboard and the homepage teaser, which both want
 * to show each player's main-champion build.
 */
export function useBuildAssets(patch: MaybeRefOrGetter<string | null | undefined>) {
  const { data: runeTreeData } = useStaticRuneTree(patch)
  const { data: itemsData } = useStaticItems(patch)

  const runeTree = computed(() => runeTreeData.value ?? null)
  const itemsMap = computed(() => itemsData.value ?? {})

  const { perk, perkStyle, item } = useBuildResolvers(runeTree, itemsMap)

  return { runeTree, itemsMap, perk, perkStyle, item }
}

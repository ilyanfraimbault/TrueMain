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
 * (#1231). A reactive `key` refetches when it changes.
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

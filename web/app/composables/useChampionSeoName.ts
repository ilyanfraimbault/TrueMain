import type { ChampionStaticData } from '#shared/types/static-data'

/**
 * SSR-safe champion display name for `<head>`, shared by the global champion
 * page and its player-scoped twin (`pages/champions/[slug].vue` and
 * `pages/truemains/[nameTag]/champions/[slug].vue`).
 *
 * Meta-only fetch: the `displayName` both pages render comes from client-only
 * (`server: false`) statics, chosen to avoid hydration mismatches on the visual
 * build content, which means it is always null during SSR — the exact HTML
 * Google indexes would permanently read "Champion {id}" instead of the champion
 * name. `<head>` tags aren't part of Vue's DOM diff, so a dedicated SSR-enabled
 * fetch here carries no hydration risk. It hits the same
 * `defineCachedEventHandler` (1h TTL) as `useChampionStatic`, so it's a cache
 * hit, not an extra DDragon round trip.
 *
 * Awaited server-side only — hence the `async` signature. A client-side
 * navigation holds the outgoing page under the loading bar only for the data
 * the page renders; a `<head>`-only value is no reason to lengthen it.
 *
 * The key carries the patch, so the read asks again once `selectedPatch`
 * resolves (it starts empty and lands a tick later) rather than holding the
 * unpatched answer under the patched key.
 */
export async function useChampionSeoName(
  championId: MaybeRefOrGetter<number>,
  patch: MaybeRefOrGetter<string | null | undefined>,
  fallbackName: MaybeRefOrGetter<string | null | undefined>,
) {
  const championIdRef = computed(() => toValue(championId))
  const patchRef = computed(() => toValue(patch) || undefined)

  const seoStaticFetch = useApiRead(
    (apiFetch, signal) => apiFetch<ChampionStaticData>(
      `/static/${championIdRef.value}`,
      { query: { patch: patchRef.value }, signal },
    ),
    {
      key: () => `champion-seo-name-${championIdRef.value}-${patchRef.value ?? 'none'}`,
      server: true,
      lazy: false,
    },
  )
  if (import.meta.server) await seoStaticFetch

  const seoDisplayName = computed<string | null>(
    () => seoStaticFetch.data.value?.championName ?? toValue(fallbackName) ?? null,
  )

  return { seoDisplayName }
}

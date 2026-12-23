import type { ChampionOverviewReadModel } from '#shared/contract/api'

/**
 * Homepage-sized champion snapshot: the lifetime "games analyzed" total
 * plus a short, pre-sorted slice of the top tier-list rows — `GET /champions/overview`.
 * Client-only (`server: false`) with a homepage-own key: the /champions page's
 * cache key is shaped for its own filter state, so sharing it would couple the
 * two pages' cache lifecycles for no gain.
 *
 * Not lazy: awaited, it settles once the fetch has, so the homepage can hold a
 * client-side navigation under the loading bar until it is in. A hard
 * load still resolves it at once — `server: false` defers the fetch past
 * hydration — and keeps its skeleton.
 */
export function useChampionOverview() {
  return useApiRead(
    (apiFetch, signal) => apiFetch<ChampionOverviewReadModel>('/champions/overview', { signal }),
    { key: () => 'home-champion-overview', lazy: false },
  )
}

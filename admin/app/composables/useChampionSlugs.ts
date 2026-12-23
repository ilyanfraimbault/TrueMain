import type { ChampionSlugMap } from '#site-shared/types/static-data'

/**
 * `championId → url slug` from `/api/static/champion-slugs`, the map the public
 * site's router and links resolve (`web/layers/nitro`), read here to link a
 * champion to its page on the site. Kept for the session like the champion
 * list: a champion's slug never moves between two navigations. Until it
 * lands (or when it fails) the links fall back to the numeric id, which the site
 * redirects.
 */
const CHAMPION_SLUGS_KEY = 'static:champion-slugs'

export function useChampionSlugs() {
  const { data } = useFetch<ChampionSlugMap>('/api/static/champion-slugs', {
    key: CHAMPION_SLUGS_KEY,
    getCachedData: sessionPayload<ChampionSlugMap>,
  })
  return { slugs: data }
}

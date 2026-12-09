import type { LocationQuery, LocationQueryRaw } from 'vue-router'
import type { ChampionSlugMap } from '#shared/types/static-data'
import { buildChampionIdBySlug, resolveChampionParam } from '#shared/utils/champion-slug'

const CHAMPION_KEYS = ['champion', 'opponent'] as const

/**
 * `/matchup?champion=ahri&opponent=zed` (#2723): internal links write ids, but a
 * hand-written or shared link names the champion, and the page reads ids only.
 * Returns the query with each known slug rewritten to its id and each unknown
 * one dropped — so the URL never claims a pick the board does not show — or
 * `null` when nothing has to change.
 *
 * An empty slug map changes nothing: the map failed to load, so a real slug and
 * a typo look the same (the champion guard's `unavailable` case), and dropping
 * the pick would lose it for good on a link the reader can simply reload.
 */
export function matchupQueryWithIds(
  query: LocationQuery,
  slugs: ChampionSlugMap | null | undefined,
): LocationQueryRaw | null {
  if (!slugs || Object.keys(slugs).length === 0) return null
  const idBySlug = buildChampionIdBySlug(slugs)

  const next: LocationQueryRaw = { ...query }
  let changed = false
  for (const key of CHAMPION_KEYS) {
    const value = query[key]
    if (typeof value !== 'string' || /^\d+$/.test(value)) continue
    const championId = resolveChampionParam(value, slugs, idBySlug).championId
    // `undefined` drops the key: vue-router leaves it out of the URL.
    next[key] = championId ? String(championId) : undefined
    changed = true
  }
  return changed ? next : null
}

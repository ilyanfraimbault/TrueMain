import type { ChampionItemContextResponse } from '#shared/contract/api'

/**
 * The situational build context of the displayed slice (#1451).
 *
 * No `eloBracket` is sent: the verdicts carry no rank dimension, so one would be a
 * dead parameter that reads — in the network tab and to the next person here — as
 * if the page's rank filter reached this section. It does not, and the card says so.
 *
 * `server: false` like every other build panel: the champion page's SSR payload is the
 * build summary alone (#149), and this is hover content nobody sees before hydration.
 */
export function useChampionItemContext(
  championId: MaybeRefOrGetter<number>,
  position: MaybeRefOrGetter<string | null | undefined>,
  patch: MaybeRefOrGetter<string | null | undefined>,
) {
  const slice = () => ({
    position: toValue(position) || undefined,
    patch: toValue(patch) || undefined,
  })

  return useApiRead((apiFetch, signal) => {
    const query = slice()
    // The lane is required server-side, so hold rather than fire a 400 while the
    // champion page is still resolving which lane it is showing.
    if (!toValue(championId) || !query.position) return null
    return apiFetch<ChampionItemContextResponse>(`/champions/${toValue(championId)}/item-context`, { query: compactQuery(query), signal })
  }, {
    key: () => apiReadKey('champion-item-context', [toValue(championId), slice().position, slice().patch], '|'),
    default: (): ChampionItemContextResponse => ({
      championId: toValue(championId),
      position: toValue(position) || '',
      patch: toValue(patch) || null,
      allRanks: true,
      items: [],
      routes: [],
    }),
  })
}

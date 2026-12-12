import type { ChampionTrendReadModel } from '#shared/contract/api'
import { championSliceQuery } from '#common/utils/champion-slice-query'

/**
 * Per-patch winrate / pickrate series for the champion detail trend chart.
 *
 * The position, the rank filter and the population are forwarded, never the
 * patch — the series intentionally spans the recent patches the backend
 * selects, so pinning a single `patch` would collapse it to one point. The rank
 * and population make the banner's moves and the chart describe the page's
 * slice (#2353); omitted, the API reads every rank and mains only (the desktop
 * app's slice). Keyed on all four so it re-fetches when any of them changes.
 * `server: false` mirrors `useChampion`: the detail page is client-rendered,
 * which keeps the chart (a `<ClientOnly>` consumer) free of hydration
 * mismatches.
 *
 * `enabled` gates the request: the detail page derives the lane from the
 * resolved champion, so it holds the fetch until that lands. Without the gate
 * the first render fires with an unresolved (null) position and a second
 * request fires the instant the champion's lane arrives — two calls per load.
 *
 * Bind skeletons to the returned `pending`, not to `status`: a closed gate
 * resolves an empty series straight to `success`, so `status` alone would read
 * "loaded, no points" for the whole champion fetch and the chart would flash
 * its no-data state before filling in. `pending` folds the gate in (and
 * supersedes Nuxt's own `pending`, which only knows about the request).
 */
/** The trend's cache key: one entry per champion, lane, rank filter and population. */
export function championTrendKey(
  championId: number,
  position: string | undefined,
  eloBracket: string | undefined,
  everyone: boolean,
): string {
  return apiReadKey('champion-trend', [championId, position, eloBracket, everyone ? 'everyone' : 'truemains'])
}

export function useChampionTrend(
  championId: MaybeRefOrGetter<number>,
  position: MaybeRefOrGetter<string | null | undefined>,
  enabled: MaybeRefOrGetter<boolean> = true,
  slice: {
    eloBracket?: MaybeRefOrGetter<string | null | undefined>
    truemainsOnly?: MaybeRefOrGetter<boolean | undefined>
  } = {},
) {
  const scope = () => ({
    position: toValue(position) || undefined,
    eloBracket: toValue(slice.eloBracket) || undefined,
    // Mains only is the API's default, so only the wider population is sent.
    everyone: toValue(slice.truemainsOnly) === false,
  })

  return useApiRead((apiFetch, signal) => {
    const { position, eloBracket, everyone } = scope()
    return apiFetch<ChampionTrendReadModel>(`/champions/${toValue(championId)}/trend`, {
      query: championSliceQuery({ position, eloBracket, truemainsOnly: !everyone }),
      signal,
    })
  }, {
    key: () => {
      const { position, eloBracket, everyone } = scope()
      return championTrendKey(toValue(championId), position, eloBracket, everyone)
    },
    // Hold an empty series until the gate opens so we never fire a throwaway
    // request with a not-yet-resolved lane.
    gate: enabled,
    default: (): ChampionTrendReadModel => ({ championId: toValue(championId), position: '', points: [] }),
  })
}

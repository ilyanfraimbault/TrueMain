import type { ChampionScalingResponse } from '#shared/contract/api'

/**
 * Win rate by game duration for the champion page (#537): patch-scoped, keyed on
 * (champion, position, patch, rank) so it re-fetches when any filter changes,
 * and client-only like the champion read.
 *
 * `enabled` holds the request until the champion's lane resolves, so it fires
 * once with the lane instead of once with none and again when it lands. Bind
 * skeletons to the returned `pending`, not `status`: while the gate is shut the
 * handler resolves an empty model straight to `success`, so `status` alone would
 * flash the chart's no-data state for the whole champion fetch.
 */
export function useChampionScaling(
  championId: MaybeRefOrGetter<number>,
  position: MaybeRefOrGetter<string | null | undefined>,
  patch: MaybeRefOrGetter<string | null | undefined>,
  enabled: MaybeRefOrGetter<boolean> = true,
  eloBracket: MaybeRefOrGetter<string | null | undefined> = undefined,
) {
  const slice = () => ({
    position: toValue(position) || undefined,
    patch: toValue(patch) || undefined,
    eloBracket: toValue(eloBracket) || undefined,
  })

  return useApiRead(
    (apiFetch, signal) => apiFetch<ChampionScalingResponse>(`/champions/${toValue(championId)}/scaling`, { query: compactQuery(slice()), signal }),
    {
      key: () => {
        const { position, patch, eloBracket } = slice()
        return apiReadKey('champion-scaling', [toValue(championId), position, patch, eloBracket], '|')
      },
      gate: () => toValue(enabled) && Boolean(toValue(position)),
      default: (): ChampionScalingResponse => ({
        championId: toValue(championId),
        position: toValue(position) || '',
        patch: toValue(patch) || null,
        buckets: [],
        scalingIndex: null,
      }),
    },
  )
}

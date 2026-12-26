import type { ChampionStaticData } from '#shared/types/static-data'
import { EMPTY_CHAMPION_STATIC } from '#shared/utils/static-data'

export function useChampionStatic(
  championId: MaybeRefOrGetter<number>,
  patch: MaybeRefOrGetter<string | null>,
) {
  return useStaticFetch<ChampionStaticData>(
    () => `champion-static-${toValue(championId)}-${toValue(patch) || 'none'}`,
    () => `/static/${toValue(championId)}`,
    {
      query: () => ({ patch: toValue(patch) ?? '' }),
      default: () => EMPTY_CHAMPION_STATIC,
      server: false,
    },
  )
}

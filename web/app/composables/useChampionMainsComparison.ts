import type { ChampionMainsComparisonResponse } from '#shared/contract/api'
import type { ChampionPosition } from '#shared/utils/positions'

export interface UseChampionMainsComparisonOptions {
  /**
   * Riot ID of a specific main to compare against (`Name#TAG`). Omitted, the
   * comparison uses the aggregate of every tracked main of the champion.
   */
  mainRiotId?: MaybeRefOrGetter<string | null | undefined>
  /** Lane both sides are narrowed to. Null compares across every lane. */
  position?: MaybeRefOrGetter<ChampionPosition | null | undefined>
}

/**
 * Head-to-head between a Riot account and a champion's mains (#528). Idle until
 * a Riot ID is supplied — there is nothing to fetch before the user names an
 * account — and purely client-side: the account only exists once typed.
 *
 * The endpoint answers 200 for every resolvable request, including for an
 * account we have never ingested (`status: 'UNKNOWN_ACCOUNT'`), so the caller
 * branches on `status` rather than on an error. A malformed Riot ID is the only
 * 400, and it resolves to null here so the panel can show its own hint instead
 * of an error toast.
 *
 * Deliberately not patch-scoped: retention already limits stored participants
 * to the recent patches, and pinning one on top would shred an already thin
 * per-player sample.
 */
export function useChampionMainsComparison(
  championId: MaybeRefOrGetter<number>,
  riotId: MaybeRefOrGetter<string | null | undefined>,
  options: UseChampionMainsComparisonOptions = {},
) {
  const slice = () => ({
    account: toValue(riotId)?.trim() || null,
    main: toValue(options.mainRiotId)?.trim() || null,
    position: toValue(options.position) ?? null,
  })

  return useApiRead((apiFetch, signal) => {
    const query = slice()
    if (!query.account) return null
    return apiFetch<ChampionMainsComparisonResponse>(`/champions/${toValue(championId)}/mains-comparison`, { query: compactQuery(query), signal })
  }, {
    key: () => {
      const { account, main, position } = slice()
      return apiReadKey('champion-mains-comparison', [toValue(championId), account, main, position])
    },
    // A Riot ID the backend can't parse → the panel's own "use Name#TAG" hint,
    // not an error toast. Anything else propagates.
    nullOn: [400],
  })
}

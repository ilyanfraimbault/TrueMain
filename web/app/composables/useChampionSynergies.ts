import type { ChampionSynergiesResponse, ChampionTrioSynergiesResponse } from '#shared/contract/api'
import type { ChampionPosition } from '#shared/utils/positions'

export interface UseChampionSynergiesOptions {
  /**
   * Narrow to a single partner lane. Sent as `?partnerPosition=<value>`; null
   * asks for every lane. Only the returned list changes — the cohort reference
   * point behind each synergy is a property of the scope, not of the filter.
   */
  partnerPosition?: MaybeRefOrGetter<ChampionPosition | null | undefined>
  /** Elo filter (exact tier or cumulative "X+" threshold). Sent as `?eloBracket=`. */
  eloBracket?: MaybeRefOrGetter<string | null | undefined>
  /** Patch (`major.minor`); omitted means every patch the aggregate holds. */
  patch?: MaybeRefOrGetter<string | null | undefined>
}

/**
 * Fetches a champion's best duo partners at a lane, ranked by synergy rather
 * than by raw pair win rate. Fires once a position is known.
 */
export function useChampionSynergies(
  championId: MaybeRefOrGetter<number>,
  position: MaybeRefOrGetter<ChampionPosition | null>,
  options: UseChampionSynergiesOptions = {},
) {
  const slice = () => ({
    position: toValue(position),
    partnerPosition: toValue(options.partnerPosition) || undefined,
    eloBracket: toValue(options.eloBracket) || undefined,
    patch: toValue(options.patch) || undefined,
  })

  return useApiRead((apiFetch, signal) => {
    const query = slice()
    if (!query.position) return null
    return apiFetch<ChampionSynergiesResponse>(`/champions/${toValue(championId)}/synergies`, { query: compactQuery(query), signal })
  }, {
    key: () => {
      const { position, partnerPosition, eloBracket, patch } = slice()
      return apiReadKey('champion-synergies', [toValue(championId), position, partnerPosition, eloBracket, patch])
    },
  })
}

/**
 * Fetches the third picks for an already-chosen duo. Idle until a partner is
 * selected — the endpoint is a live join, so it is never fired speculatively.
 */
export function useChampionTrioSynergies(
  championId: MaybeRefOrGetter<number>,
  position: MaybeRefOrGetter<ChampionPosition | null>,
  partnerChampionId: MaybeRefOrGetter<number | null>,
  partnerPosition: MaybeRefOrGetter<string | null>,
  options: Omit<UseChampionSynergiesOptions, 'partnerPosition'> = {},
) {
  const slice = () => ({
    position: toValue(position),
    partner: toValue(partnerChampionId),
    partnerPosition: toValue(partnerPosition),
    eloBracket: toValue(options.eloBracket) || undefined,
    patch: toValue(options.patch) || undefined,
  })

  return useApiRead((apiFetch, signal) => {
    const query = slice()
    // No duo picked yet — resolve to null rather than calling the live join.
    if (!query.position || query.partner == null || !query.partnerPosition) return null
    return apiFetch<ChampionTrioSynergiesResponse>(`/champions/${toValue(championId)}/synergies/trios`, { query: compactQuery(query), signal })
  }, {
    key: () => {
      const { position, partner, partnerPosition, eloBracket, patch } = slice()
      return apiReadKey('champion-trio-synergies', [toValue(championId), position, partner, partnerPosition, eloBracket, patch])
    },
  })
}

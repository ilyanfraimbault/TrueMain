import type { PlayerChampionPerformanceResponse } from '#shared/contract/api'
import type { PositionFilter } from '#shared/utils/positions'

export interface UsePlayerChampionPerformanceOptions {
  /** Patch to pin; omitted means every patch. */
  patch?: MaybeRefOrGetter<string | null | undefined>
  /** Position to pin; omitted or `ALL` means every position. */
  position?: MaybeRefOrGetter<PositionFilter | null | undefined>
  /**
   * Holds the request while false, for a caller whose slice is still resolving.
   * Bind skeletons to the returned `pending`: a held read resolves null straight
   * to `success`.
   */
  enabled?: MaybeRefOrGetter<boolean>
}

/**
 * Fetches the aggregate performance score for a player on a champion — the
 * average of TrueMain's per-match score over their recent ranked games, with
 * the per-component breakdown behind it (see docs/performance-score.md).
 *
 * Client-only and below the fold. A 404 means the account is unknown, which is
 * an empty state rather than
 * an error, so it resolves to `null`; a player whose sample is merely thin comes
 * back as a 200 with `games` below `minGames` and every average null, which the
 * card renders as its own honest notice. Every other status propagates.
 */
export function usePlayerChampionPerformance(
  nameTag: MaybeRefOrGetter<string>,
  championId: MaybeRefOrGetter<number>,
  options: UsePlayerChampionPerformanceOptions = {},
) {
  const slice = () => ({
    patch: toValue(options.patch) || undefined,
    position: toValue(options.position) || undefined,
  })

  return useApiRead((apiFetch, signal) => {
    const tag = toValue(nameTag)
    if (!tag) return null
    return apiFetch<PlayerChampionPerformanceResponse>(
      `/truemains/${encodeURIComponent(tag)}/champions/${toValue(championId)}/performance`,
      { query: compactQuery(slice()), signal },
    )
  }, {
    key: () => apiReadKey('player-champion-performance', [toValue(nameTag), toValue(championId), slice().patch, slice().position]),
    nullOn: [404],
    gate: options.enabled,
  })
}

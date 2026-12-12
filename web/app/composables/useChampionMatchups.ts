import type { ChampionMatchupsResponse } from '#shared/contract/api'
import type { PositionFilter } from '#shared/utils/positions'

export interface UseChampionMatchupsOptions {
  /**
   * When set, scope to a single player via
   * `GET /api/truemains/{nameTag}/champions/{id}/matchups` instead of the
   * global endpoint. Same contract, different pool.
   */
  nameTag?: MaybeRefOrGetter<string | undefined>
  /**
   * When set, ask the backend for just this opponent's head-to-head (a single
   * entry, or none) rather than the full leaderboard. Sent as `?opponent=<id>`.
   */
  opponentChampionId?: MaybeRefOrGetter<number | null | undefined>
  /**
   * Elo filter (exact tier or cumulative "X+" threshold) for the global slice.
   * Ignored for the player-scoped (`nameTag`) route — a single player's games
   * are one rank. Sent as `?eloBracket=<value>`.
   */
  eloBracket?: MaybeRefOrGetter<string | null | undefined>
  /**
   * Patch to scope the matchups to (`major.minor`). Omitted means every patch the
   * aggregate still holds — which is *more* patches than the rest of the champion
   * page shows, since matchup rows outlive the raw matches they were folded from.
   * Callers on a patch-filtered page must pass their patch or the panel silently
   * answers a different question than the header above it.
   */
  patch?: MaybeRefOrGetter<string | null | undefined>
}

/**
 * Fetches a champion's lane matchups at a position: the full list the table
 * slices into best/worst, or — when `opponentChampionId` is set — just that one
 * head-to-head (the backend seeks the single aggregate row and applies no floor
 * at all, so a one-game meeting still answers). Global by default; pass `nameTag`
 * to scope to one player — whose route also takes `ALL`, every position at once.
 * Fires once a position is known. A 404 (unknown player)
 * resolves to null so the table can render an empty state rather than an error.
 */
export function useChampionMatchups(
  championId: MaybeRefOrGetter<number>,
  position: MaybeRefOrGetter<PositionFilter | null>,
  options: UseChampionMatchupsOptions = {},
) {
  const slice = () => {
    const nameTag = toValue(options.nameTag) || undefined
    return {
      nameTag,
      position: toValue(position),
      opponent: toValue(options.opponentChampionId) ?? undefined,
      // The player-scoped route is one player's own games — a rank filter is
      // meaningless there, so only the global slice forwards the bracket.
      eloBracket: nameTag ? undefined : toValue(options.eloBracket) || undefined,
      patch: toValue(options.patch) || undefined,
    }
  }

  return useApiRead((apiFetch, signal) => {
    const { nameTag, ...slicedQuery } = slice()
    if (!slicedQuery.position) return null
    const id = toValue(championId)
    const query = compactQuery(slicedQuery)
    return nameTag
      ? apiFetch<ChampionMatchupsResponse>(`/truemains/${encodeURIComponent(nameTag)}/champions/${id}/matchups`, { query, signal })
      : apiFetch<ChampionMatchupsResponse>(`/champions/${id}/matchups`, { query, signal })
  }, {
    key: () => {
      const { nameTag, position, opponent, eloBracket, patch } = slice()
      return apiReadKey('champion-matchups', [nameTag ?? 'global', toValue(championId), position, opponent, eloBracket, patch])
    },
    // Unknown player (player-scoped route) → empty state, not an error. Any
    // other status propagates so callers can surface it.
    nullOn: [404],
  })
}

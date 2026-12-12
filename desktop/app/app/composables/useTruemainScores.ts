import type { MatchSummariesResponse } from '#shared/contract/api'
import type { GameScore } from '~/utils/match-summary'
import { useKeyedRead } from '~/composables/useKeyedRead'

/** TrueMain's page size ceiling for a player's matches. */
const MATCHES_PAGE = 50

/**
 * TrueMain's own score of the player's games it holds, keyed by the client's
 * game id (#2075): a match row prefers it to grading the client's copy, so a
 * game reads the same on the dashboard as on the site. One read of the latest
 * page per Riot ID and session; a player TrueMain does not track (a 404), and
 * every game past that page, is graded from the client — the same model, pinned
 * by the shared vectors.
 */
export function useTruemainScores(nameTag: MaybeRefOrGetter<string>) {
  const { record } = usePlayerRecord()
  const scores = useKeyedRead<Record<string, GameScore>>('truemain-scores')

  watch(() => [toValue(nameTag), record.value?.platformId ?? null] as const, ([tag, platformId]) => {
    if (!tag || !platformId) return
    void scores.load(tag, () => readScores(tag, platformId))
  }, { immediate: true })

  return computed(() => scores.answerOf(toValue(nameTag)) ?? {})
}

/** The latest page's scores on the player's platform; none for a player TrueMain does not track, or when it is unreachable. */
async function readScores(tag: string, platformId: string): Promise<Record<string, GameScore>> {
  const answer = await apiGet<MatchSummariesResponse>(
    `/truemains/${encodeURIComponent(tag)}/matches`,
    { pageSize: MATCHES_PAGE },
    { background: true },
  ).catch(() => null)
  const prefix = `${platformId}_`
  const byGame: Record<string, GameScore> = {}
  for (const { matchId, self } of answer?.matches ?? []) {
    if (!matchId.startsWith(prefix)) continue
    byGame[matchId.slice(prefix.length)] = {
      performanceScore: self.performanceScore,
      placement: self.placement,
      isMvp: self.isMvp,
      isAce: self.isAce,
    }
  }
  return byGame
}

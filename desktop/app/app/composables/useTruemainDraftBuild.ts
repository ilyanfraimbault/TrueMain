import type { CompositionBuildResponse } from '#shared/contract/api'
import type { CompositionBuildRequest } from '~/types/build'
import type { DraftBuild } from '~/composables/useDraftBuild'
import { draftBuildOf } from '~/composables/useDraftBuild'
import { useKeyedRead } from '~/composables/useKeyedRead'

/** A main's draft build: `null` when they have no game of this draft to read it from. */
type Answer = DraftBuild | null

/**
 * One true main's own build against the draft as it stands (#1987): the draft's
 * composition build, read from their games alone (`player` on the request). A
 * main who never faced the lane opponent, or never played the champion on the
 * lane, answers `null` — the view then shows their usual build.
 *
 * Asked without the draft build's `replaces` key, which keeps a single request
 * in flight and would cancel the draft's own build.
 * Answers are kept for the session, per main and per draft; a failed ask is not,
 * so the next click asks again.
 */
export function useTruemainDraftBuild() {
  const reads = useKeyedRead<Answer>('truemain-draft-builds')

  const keyOf = (nameTag: string, championId: number, request: CompositionBuildRequest) =>
    `${nameTag}:${championId}:${JSON.stringify(request)}`

  const load = (nameTag: string, championId: number, request: CompositionBuildRequest) =>
    reads.load(keyOf(nameTag, championId, request), async () => {
      const answer = await apiPost<CompositionBuildResponse>(`/champions/${championId}/composition-build`, { ...request, player: nameTag })
      const found = !(answer.matchupRequested && !answer.matchupFound) && answer.build.gamesConsidered > 0
      return found ? draftBuildOf(championId, answer) : null
    })

  /** Their draft build, `null` without one, `undefined` while it has not come back. */
  const answerOf = (nameTag: string, championId: number, request: CompositionBuildRequest) => reads.answerOf(keyOf(nameTag, championId, request))
  const hasFailed = (nameTag: string, championId: number, request: CompositionBuildRequest) => reads.errorOf(keyOf(nameTag, championId, request)) !== null

  return { load, answerOf, hasFailed }
}

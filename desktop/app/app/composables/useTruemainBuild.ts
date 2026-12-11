import type { ChampionResponse } from '#shared/contract/api'
import { useKeyedRead } from '~/composables/useKeyedRead'

/** A true main's builds on one champion: `undefined` while unasked, `null` when they have none to show. */
type Answer = ChampionResponse | null

/**
 * One true main's own build on a champion — the site's player-scoped champion
 * endpoint (`/truemains/{nameTag}/champions/{id}`), which picks the player's
 * most recent patch with enough games. Asked on the lane the view is for
 * first; a main who never played the champion there is asked across lanes, so
 * a click on them still shows what they run. Answers are kept for the session;
 * an ask that failed for another reason than "no build" is not, so the next
 * click asks again.
 */
export function useTruemainBuild() {
  const reads = useKeyedRead<Answer>('truemain-builds')

  const keyOf = (nameTag: string, championId: number, position: string) => `${nameTag}:${championId}:${position}`

  const notFound = (cause: unknown) =>
    (cause as { statusCode?: number } | null)?.statusCode === 404 || /answered 404 /.test(String(cause))

  async function ask(nameTag: string, championId: number, position: string | null) {
    return await apiGet<ChampionResponse>(`/truemains/${encodeURIComponent(nameTag)}/champions/${championId}`, { position })
  }

  /** On this lane, else across lanes; `null` when neither has a build, thrown when the ask itself failed. */
  async function resolve(nameTag: string, championId: number, position: string): Promise<Answer> {
    try {
      return await ask(nameTag, championId, position)
    }
    catch (cause) {
      if (!notFound(cause)) throw cause
    }
    try {
      return await ask(nameTag, championId, null)
    }
    catch (cause) {
      if (!notFound(cause)) throw cause
      return null
    }
  }

  const load = (nameTag: string, championId: number, position: string) =>
    reads.load(keyOf(nameTag, championId, position), async () => {
      const answer = await resolve(nameTag, championId, position)
      return answer?.builds.length ? answer : null
    })

  /** The answer for a main, or `undefined` while it has not come back. */
  const answerOf = (nameTag: string, championId: number, position: string) => reads.answerOf(keyOf(nameTag, championId, position))
  const isPending = (nameTag: string, championId: number, position: string) => reads.isPending(keyOf(nameTag, championId, position))
  const hasFailed = (nameTag: string, championId: number, position: string) => reads.errorOf(keyOf(nameTag, championId, position)) !== null

  return { load, answerOf, isPending, hasFailed }
}

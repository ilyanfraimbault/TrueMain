import type { BuildCoreView, CompositionBuildRequest } from '~/types/build'
import type { BuildTreeNodeReadModel, ChampionResponse, CompositionBuildResponse, CompositionLaneReadModel } from '#shared/contract/api'
import { apiGet, apiPost } from '~/composables/useApi'
import { isSuperseded } from '~/utils/shell-error'
import { useLatestRead } from '#common/composables/useLatestRead'

/** Whose build to show: a champion on its lane, and the draft around it from its side. */
export interface BuildSubject {
  championId: number
  request: CompositionBuildRequest
}

/** What the panel draws: one build, the tree behind it, and how its lane goes. */
export interface DraftBuild {
  /** The champion this build is for — the panel may be showing someone else's. */
  championId: number
  core: BuildCoreView
  firstItemId: number
  buildTree: BuildTreeNodeReadModel[]
  games: number
  wins: number
  /** The lane at 15 over the sampled games; null on the standard fallback. */
  lane: CompositionLaneReadModel | null
  /** `draft` — computed for this composition; `standard` — the lane build, the matchup never having been recorded. */
  source: 'draft' | 'standard'
}

/** A composition build as the panel draws it, for `championId`. */
export function draftBuildOf(championId: number, answer: CompositionBuildResponse): DraftBuild {
  const { corePath, firstItemId, buildTree, gamesConsidered, wins, ...rest } = answer.build
  return {
    championId,
    core: { ...rest, itemPath: corePath },
    firstItemId,
    buildTree,
    games: gamesConsidered,
    wins,
    lane: answer.lane,
    source: 'draft',
  }
}

/**
 * Picks landing in quick succession — a double lock, the lane answer following
 * an enemy pick — collapse into one request instead of one each.
 */
const DEBOUNCE_MS = 150

/**
 * The build for one champion against the draft as it stands — the endpoint
 * behind the site's matchup page, fed every locked pick of both teams.
 *
 * It re-asks whenever the subject changes: a lock, a lane correction, another
 * champion clicked. A change landing while a request is out cancels that
 * request — aborted in Rust, its answer dropped in a browser — and asks again: the panel never waits on an answer to a draft that no longer
 * exists.
 */
export function useDraftBuild(subject: Ref<BuildSubject | null>) {
  /**
   * Watched as a string: the draft is replaced on every client push, the timer
   * ticking included, and only a change in the picks is a reason to ask again.
   */
  const key = computed(() => JSON.stringify(subject.value))

  async function post(champion: number, body: CompositionBuildRequest, signal: AbortSignal) {
    return await apiPost<CompositionBuildResponse>(`/champions/${champion}/composition-build`, body, {}, { background: true, replaces: 'draft-build', signal })
  }

  async function standard(champion: number, position: string, signal: AbortSignal): Promise<DraftBuild | null> {
    const answer = await apiGet<ChampionResponse>(`/champions/${champion}`, { position }, { background: true, signal })
    const first = answer.builds[0]
    if (!first) return null
    return {
      championId: champion,
      core: first.core,
      firstItemId: first.firstItemId,
      buildTree: first.buildTree,
      games: first.games,
      wins: Math.round(first.games * first.winRate),
      lane: null,
      source: 'standard',
    }
  }

  async function load(signal: AbortSignal, { championId, request }: BuildSubject) {
    const answer = await post(championId, request, signal)
    // The lane opponent was never recorded against this champion: the lane
    // build is the only answer there is, and the panel says it is that one.
    return answer.matchupRequested && !answer.matchupFound
      ? await standard(championId, request.position, signal)
      : draftBuildOf(championId, answer)
  }

  const { data: build, pending, error, run, cancel } = useLatestRead(load, { debounce: DEBOUNCE_MS, keepOnError: true })

  watch(
    key,
    () => {
      // The request out is for a draft that just stopped existing: drop it now,
      // not when the next one starts, or its answer could land in between.
      cancel()
      const next = subject.value
      if (next === null) {
        build.value = null
        return
      }
      pending.value = true
      // Another champion makes the build on screen wrong, not just stale.
      if (next.championId !== build.value?.championId) build.value = null
      void run(next)
    },
    { immediate: true },
  )

  return {
    build,
    pending,
    error: computed(() => (error.value === null || isSuperseded(error.value) ? null : String(error.value))),
  }
}

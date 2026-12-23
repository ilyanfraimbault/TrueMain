import type { DraftCandidateReadModel, DraftRecommendationResponse } from '#shared/contract/api'
import type { DraftState } from '~/types/lcu'
import { apiPost } from '~/composables/useApi'
import { useLatestRead } from '#common/composables/useLatestRead'

/** Our allies' champions keyed by lane, locked ones or hovered ones. */
function alliesByLane(draft: DraftState | null, locked: boolean): Record<string, number> {
  return Object.fromEntries((draft?.myTeam ?? [])
    .filter(slot => slot.locked === locked && !slot.isMe && slot.championId !== null && slot.position)
    .map(slot => [slot.position, slot.championId!]))
}

/** Picks and corrections landing together collapse into one request. */
const DEBOUNCE_MS = 120

/** What the endpoint scores in one request (`MaxCandidates` on the API). */
const CANDIDATES_PER_REQUEST = 40

/**
 * The endpoint's own order, restated for answers merged from several requests:
 * the score, then the id. Each candidate's score depends on it alone, so
 * batches merge without distortion. Thin samples are not pushed back: the
 * score already discounts a delta by how few games it rests on.
 */
function byServerOrder(a: DraftCandidateReadModel, b: DraftCandidateReadModel) {
  return b.score - a.score || a.championId - b.championId
}

/**
 * The draft answer for the current champion select: the enemy lanes, our lane
 * opponent, and the candidates ranked against both.
 *
 * Re-requested whenever the draft, the user's lane corrections or the pool
 * change. The previous enemy placement is sent back so an equally-good
 * re-solve keeps the panel where it is: picks land one at a time, and a panel
 * that reshuffles while it is being read — with a timer running — is worse
 * than one that is slightly wrong.
 */
export function useDraftRecommendation(
  draft: Ref<DraftState | null>,
  pinnedLanes: Ref<Record<number, string>>,
  candidates: Ref<number[]>,
  /** The player's bracket (`useDraftEloBracket`); null reads every bracket. */
  eloBracket: Ref<string | null> = ref(null),
) {
  /** Allies locked in, keyed by the lane the client assigned them — the synergy's input. */
  const allies = computed(() => alliesByLane(draft.value, true))

  /** Allies only hovering, keyed the same way: counted at half weight and never suggested to us. */
  const hoveredAllies = computed(() => alliesByLane(draft.value, false))

  async function fetchRecommendation(signal: AbortSignal): Promise<DraftRecommendationResponse | null> {
    const state = draft.value
    if (!state || !state.myPosition) return null

    const base = {
      position: state.myPosition,
      enemyChampions: state.enemyChampions,
      pinnedEnemyLanes: pinnedLanes.value,
      previousEnemyLanes: Object.fromEntries(
        (recommendation.value?.enemyLanes ?? []).map(lane => [lane.championId, lane.position]),
      ),
      allies: allies.value,
      hoveredAllies: hoveredAllies.value,
      bans: [...state.allyBans, ...state.enemyBans],
      // No patch: the API reads its newest one, the previous as a per-champion fallback.
      eloBracket: eloBracket.value,
    }
    // A pool wider than one request is split, and the answers merged: the
    // lanes come from the first, the candidates from all of them.
    const batches: number[][] = []
    for (let start = 0; start < candidates.value.length; start += CANDIDATES_PER_REQUEST) {
      batches.push(candidates.value.slice(start, start + CANDIDATES_PER_REQUEST))
    }
    if (!batches.length) batches.push([])

    const answers = await Promise.all(batches.map(batch =>
      apiPost<DraftRecommendationResponse>('/champions/draft', { ...base, candidates: batch }, {}, { background: true, signal })))
    const [first] = answers
    return first ? { ...first, candidates: answers.flatMap(answer => answer.candidates).sort(byServerOrder) } : recommendation.value
  }

  // Champion select fires these faster than they come back: a stale answer
  // must not overwrite a fresher one.
  const { data: recommendation, pending, error, run } = useLatestRead(fetchRecommendation, { debounce: DEBOUNCE_MS, keepOnError: true })

  // Watched as a string: the draft object is replaced on every client push,
  // the timer ticking included, and only a change in what is asked is a reason
  // to ask again.
  const key = computed(() => JSON.stringify([
    draft.value?.enemyChampions,
    draft.value?.myPosition,
    draft.value?.allyBans,
    draft.value?.enemyBans,
    pinnedLanes.value,
    allies.value,
    hoveredAllies.value,
    candidates.value,
    eloBracket.value,
  ]))

  watch(key, () => void run(), { immediate: true })

  return { recommendation, pending, error: computed(() => (error.value === null ? null : String(error.value))) }
}

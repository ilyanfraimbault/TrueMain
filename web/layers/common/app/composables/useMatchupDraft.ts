import type { Ref } from 'vue'
// Explicit imports rather than Nuxt auto-imports: this composable is unit tested
// outside the Nuxt context (`tests/matchup-draft`).
import { computed, ref } from 'vue'
import { POSITIONS, type ChampionPosition } from '#shared/utils/positions'

export type DraftSlots = Record<ChampionPosition, number | null>

function emptySlots(): DraftSlots {
  return Object.fromEntries(POSITIONS.map(position => [position, null])) as DraftSlots
}

/** A team's picks minus the matchup's lane (an ally on the player's own position is rejected by the API). */
function withoutLane(slots: DraftSlots, position: ChampionPosition | null): DraftSlots {
  return position === null ? slots : { ...slots, [position]: null }
}

/**
 * The matchup page's ten cards, one slot per team and lane. The role picked in
 * the centre is the only thing that says whose cards are the matchup: the ally
 * card on that lane is the player's champion, the enemy card across is the
 * role opponent. Changing the role re-reads the same ten picks — nothing is
 * cleared, and a card's click never changes the role.
 */
export function useMatchupDraft(initial: {
  position: ChampionPosition | null
  championId: number | null
  opponentChampionId: number | null
}) {
  const playedPosition: Ref<ChampionPosition | null> = ref(initial.position)
  const allySlots = ref(emptySlots())
  const enemySlots = ref(emptySlots())
  if (initial.position) {
    allySlots.value[initial.position] = initial.championId
    enemySlots.value[initial.position] = initial.opponentChampionId
  }

  const playedChampionId = computed(() =>
    playedPosition.value === null ? null : allySlots.value[playedPosition.value])
  /**
   * The one pick that hard-filters the sampled games. The request carries it
   * apart from the eight context slots, folded back into the enemies only when
   * it is built.
   */
  const opponentChampionId = computed(() =>
    playedPosition.value === null ? null : enemySlots.value[playedPosition.value])

  const contextAllySlots = computed(() => withoutLane(allySlots.value, playedPosition.value))
  const contextEnemySlots = computed(() => withoutLane(enemySlots.value, playedPosition.value))

  const hasContextPicks = computed(() =>
    POSITIONS.some(position =>
      contextAllySlots.value[position] !== null || contextEnemySlots.value[position] !== null))

  /** Clears the eight context picks; the matchup's two cards stay. */
  function clearContext() {
    const position = playedPosition.value
    const keep = (slots: DraftSlots) => {
      const next = emptySlots()
      if (position) next[position] = slots[position]
      return next
    }
    allySlots.value = keep(allySlots.value)
    enemySlots.value = keep(enemySlots.value)
  }

  function setAlly(position: ChampionPosition, championId: number | null) {
    allySlots.value[position] = championId
  }

  function setEnemy(position: ChampionPosition, championId: number | null) {
    enemySlots.value[position] = championId
  }

  return {
    playedPosition,
    allySlots,
    enemySlots,
    playedChampionId,
    opponentChampionId,
    contextAllySlots,
    contextEnemySlots,
    hasContextPicks,
    clearContext,
    setAlly,
    setEnemy,
  }
}

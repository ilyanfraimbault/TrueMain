import type { Ref } from 'vue'
import type { ChampionResponse, CompositionBuildResponse } from '#shared/contract/api'
import type { GameState } from '~/types/game'
import { compositionStarter, starterBought, starterRequest } from '~/utils/next-item'

import { apiGet, apiPost } from '~/composables/useApi'
import { useLatestRead } from '#common/composables/useLatestRead'

/**
 * The starter to buy in the running game, until one is bought: the basket the
 * draft's build opens with (`POST /champions/{id}/composition-build`, the
 * endpoint behind the draft's build panel) for the ten champions on their
 * lanes, or the lane's standard build's when the matchup was never recorded.
 *
 * Asked once per game — the starter does not move with the game — and never
 * once anything but potions and the trinket is held: the app opened mid-game
 * asks for nothing.
 */
export function useStarter(game: Ref<GameState>) {
  const { idOfAlias } = useChampionStatics()
  const { items: statics } = useStaticData()

  const held = computed(() => game.value.players.find(player => player.isMe)?.items.map(item => item.itemId) ?? [])
  const bought = computed(() => starterBought(held.value, statics.value))
  const request = computed(() => starterRequest(game.value, idOfAlias))

  async function laneStarter(championId: number, position: string, signal: AbortSignal) {
    const build = await apiGet<ChampionResponse>(`/champions/${championId}`, { position }, { background: true, signal })
    return build.builds[0]?.core.starterItems ?? null
  }

  const { data: answer, run, clear } = useLatestRead(async (signal, current: NonNullable<typeof request.value>) => {
    const composition = await apiPost<CompositionBuildResponse>(`/champions/${current.championId}/composition-build`, current.body, {}, { background: true, signal })
    return compositionStarter(composition) ?? await laneStarter(current.championId, current.body.position, signal)
  })

  // Keyed on the draft, not the game state: items and gold move every reading.
  watch(
    () => (bought.value || !request.value ? '' : JSON.stringify(request.value)),
    (key, previous) => {
      if (key === previous) return
      // A starter read for another game, or another draft, must not stand in
      // while this one's is asked.
      clear()
      if (key) void run(request.value!)
    },
    { immediate: true },
  )

  // A starter that does not load is a starter not shown: the next item stands on its own.
  const starter = computed(() => (bought.value || !answer.value?.itemIds.length ? null : answer.value))

  return { starter }
}

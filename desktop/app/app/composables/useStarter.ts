import type { Ref } from 'vue'
import type { BuildItemSetReadModel, ChampionResponse, CompositionBuildResponse } from '#shared/contract/api'
import type { GameState } from '~/types/game'
import { compositionStarter, starterBought, starterRequest } from '~/utils/next-item'

import { apiGet, apiPost } from '~/composables/useApi'
import { useLatestRequest } from '#common/composables/useLatestRead'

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

  const answer = ref<BuildItemSetReadModel | null>(null)

  async function laneStarter(championId: number, position: string) {
    const build = await apiGet<ChampionResponse>(`/champions/${championId}`, { position }, { background: true })
    return build.builds[0]?.core.starterItems ?? null
  }

  const latest = useLatestRequest()
  async function ask(current: NonNullable<typeof request.value>) {
    const outcome = await latest.run(async () => {
      const composition = await apiPost<CompositionBuildResponse>(`/champions/${current.championId}/composition-build`, current.body, {}, { background: true })
      return compositionStarter(composition) ?? await laneStarter(current.championId, current.body.position)
    })
    if (!outcome.latest) return
    // A starter that does not load is a starter not shown: the next item stands on its own.
    answer.value = outcome.ok && outcome.value?.itemIds.length ? outcome.value : null
  }

  // Keyed on the draft, not the game state: items and gold move every reading.
  watch(
    () => (bought.value || !request.value ? '' : JSON.stringify(request.value)),
    (key, previous) => {
      if (key === previous) return
      // A starter read for another game, or another draft, must not stand in
      // while this one's is asked.
      answer.value = null
      latest.cancel()
      if (key) ask(request.value!)
    },
    { immediate: true },
  )

  const starter = computed(() => (bought.value ? null : answer.value))

  return { starter }
}

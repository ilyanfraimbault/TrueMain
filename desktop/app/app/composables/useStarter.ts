import type { Ref } from 'vue'
import type { ChampionResponse, CompositionBuildResponse } from '#shared/contract/api'
import type { GameState } from '~/types/game'
import { compositionStarter, starterBought, starterRequest } from '~/utils/next-item'

import { apiGet, apiPost } from '~/composables/useApi'
import { useLatestRead } from '#common/composables/useLatestRead'

type StarterRequest = NonNullable<ReturnType<typeof starterRequest>>

/** The wait before a lane read that failed is asked again. */
const RETRY_MS = 5_000

/**
 * The starter to buy in the running game, until one is bought: the basket the
 * draft's build opens with (`POST /champions/{id}/composition-build`, the
 * endpoint behind the draft's build panel) for the ten champions on their
 * lanes, or the lane's standard build's when there is none to read.
 *
 * Both are asked at once: a draft never seen can take the endpoint longer than
 * a player stays at the shop, so the lane's basket stands until the draft's
 * lands, and stays when it never does.
 *
 * Each is answered once per game — the starter does not move with the game — and
 * never asked once anything but potions and the trinket is held: the app opened
 * mid-game asks for nothing.
 */
export function useStarter(game: Ref<GameState>) {
  const { idOfAlias } = useChampionStatics()
  const { items: statics } = useStaticData()

  const held = computed(() => game.value.players.find(player => player.isMe)?.items.map(item => item.itemId) ?? [])
  const bought = computed(() => starterBought(held.value, statics.value))
  const request = computed(() => (bought.value ? null : starterRequest(game.value, idOfAlias)))

  const draft = useLatestRead(async (signal, { championId, body }: StarterRequest) =>
    compositionStarter(await apiPost<CompositionBuildResponse>(`/champions/${championId}/composition-build`, body, {}, { background: true, signal })))

  // `wait` is the retry's delay, for the debounce alone.
  const lane = useLatestRead(async (signal, championId: number, position: string, _wait: number) => {
    const build = await apiGet<ChampionResponse>(`/champions/${championId}`, { position }, { background: true, signal })
    return build.builds[0]?.core.starterItems ?? null
  }, { debounce: (_championId, _position, wait) => wait })

  function readLane(wait = 0) {
    const current = request.value
    if (current) void lane.run(current.championId, current.body.position, wait)
  }

  // Keyed on the draft, not the game state: items and gold move every reading.
  // A starter read for another game, or another draft, must not stand in while
  // this one's is asked.
  watch(() => (request.value ? JSON.stringify(request.value) : ''), () => {
    draft.clear()
    if (request.value) void draft.run(request.value)
  }, { immediate: true })

  watch(() => (request.value ? `${request.value.championId}:${request.value.body.position}` : ''), () => {
    lane.clear()
    readLane()
  }, { immediate: true })

  // The draft's read is not asked again: a failed one is a slow one, and the lane's stands in.
  watch(lane.error, (error) => {
    if (error) readLane(RETRY_MS)
  })

  // A starter that does not load is a starter not shown: the next item stands on its own.
  const starter = computed(() => {
    if (bought.value) return null
    return [draft.data.value, lane.data.value].find(basket => basket?.itemIds.length) ?? null
  })

  return { starter }
}

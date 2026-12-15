import type { Ref } from 'vue'
import type { GameState } from '~/types/game'
import type { NextItemResponse } from '~/utils/next-item'
import { nextItemRequest, nextItemSignature, noteNewItems } from '~/utils/next-item'
import { useLatestRead } from '#common/composables/useLatestRead'

/** A purchase often lands as several readings (component, then the combine); wait for the inventory to settle. */
const SETTLE_MS = 600

/**
 * The next item to complete in the running game, from the mains'
 * measured choices (`POST /champions/{id}/next-item`).
 *
 * Asked again whenever an item changes hands anywhere on the board — never on
 * a timer: the answer depends on our build and on what the game looks like,
 * and nothing else moves it. A request still out when the next one is due is
 * dropped rather than waited for.
 */
export function useNextItem(game: Ref<GameState | null>) {
  const { champions, idOfAlias } = useChampionStatics()

  /** The order our items appeared in, kept for this game only. */
  const order = useState<number[]>('next-item-order', () => [])
  /** The game the order belongs to: who we are, on what, and the latest game time it saw. */
  const orderOf = useState<{ owner: string, gameTime: number } | null>('next-item-order-of', () => null)

  // A new game starts a new order. The same player on the same champion twice
  // in a row is the common case, so the owner alone cannot tell two games
  // apart: the game ending (no state) or its clock going back both can.
  watch(game, (current) => {
    const me = current?.players.find(player => player.isMe)
    if (!current || !me) {
      orderOf.value = null
      order.value = []
      return
    }
    const owner = `${me.riotId}|${me.champion}`
    if (orderOf.value?.owner !== owner || current.gameTime < orderOf.value.gameTime) order.value = []
    orderOf.value = { owner, gameTime: current.gameTime }
    order.value = noteNewItems(order.value, me.items.map(item => item.itemId))
  }, { immediate: true, deep: true })

  // `wait` is the settle window, for the debounce alone.
  const { data: answer, pending, error, run } = useLatestRead(async (signal, _wait: number) => {
    const current = game.value
    const request = current ? nextItemRequest(current, order.value, idOfAlias) : null
    if (!request) return null
    return await apiPost<NextItemResponse>(`/champions/${request.championId}/next-item`, request.body, {}, { background: true, signal })
  }, { debounce: wait => wait, keepOnError: true })

  watch(
    () => (game.value ? `${nextItemSignature(game.value)}#${champions.value.size}` : ''),
    (signature, previous) => {
      if (!signature || signature === previous) return
      void run(previous ? SETTLE_MS : 0)
    },
    { immediate: true },
  )

  return { answer, pending, failed: computed(() => error.value !== null), order }
}

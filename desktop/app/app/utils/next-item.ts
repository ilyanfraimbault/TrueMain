import type { StaticItemData } from '#shared/types/static-data'
import type {
  BuildItemSetReadModel,
  ChampionNextItemResponse,
  CompositionBuildResponse,
  NextItemCandidateReadModel,
  NextItemOrderStepReadModel,
  NextItemReasonReadModel,
  NextItemRequest,
  NextItemSlotReadModel,
} from '#shared/contract/api'
import type { CompositionBuildRequest } from '~/types/build'
import type { GamePlayer, GameState } from '~/types/game'

/** `POST /champions/{id}/next-item` (#1749): the body, and the answer's parts by the names the app reads them under. */
export type { NextItemRequest }
export type NextItemReason = NextItemReasonReadModel
export type NextItemCandidate = NextItemCandidateReadModel
export type NextItemSlot = NextItemSlotReadModel
/** One step of the build as a row (#2101): completed, the one to complete next, or still to come. */
export type NextItemOrderStep = NextItemOrderStepReadModel
export type NextItemResponse = ChampionNextItemResponse

/**
 * The game as the endpoint takes it, from our side. Null when the request
 * cannot be made: spectating, a queue without lanes, or a champion Data
 * Dragon has not named yet.
 */
export function nextItemRequest(
  game: GameState,
  order: number[],
  championIdOf: (alias: string) => number | null,
): { championId: number, body: NextItemRequest } | null {
  const me = game.players.find(player => player.isMe)
  if (!me || !me.position) return null
  const championId = championIdOf(me.champion)
  if (!championId) return null

  const held = me.items.map(item => item.itemId)
  const participant = (player: GamePlayer) => {
    const id = championIdOf(player.champion)
    return id ? { championId: id, position: player.position || null } : null
  }
  const allies = game.players
    .filter(player => !player.isMe && player.team === me.team)
    .map(participant)
    .filter(entry => entry !== null)
  const enemies = game.players
    .filter(player => !player.isMe && player.team !== me.team)
    .map((player) => {
      const entry = participant(player)
      return entry ? { ...entry, items: player.items.map(item => item.itemId) } : null
    })
    .filter(entry => entry !== null)

  return {
    championId,
    body: {
      position: me.position,
      // What was completed, in order, then anything held the order missed.
      items: [...order, ...held.filter(id => !order.includes(id))],
      allies,
      enemies,
    },
  }
}

/**
 * The game as the composition build takes it (`POST /champions/{id}/composition-build`),
 * from our side — what the starter is read from. Players the game names no
 * lane for are left out: the endpoint places every pick on one. Null where
 * `nextItemRequest` is.
 */
export function starterRequest(
  game: GameState,
  championIdOf: (alias: string) => number | null,
): { championId: number, body: CompositionBuildRequest } | null {
  const me = game.players.find(player => player.isMe)
  if (!me || !me.position) return null
  const championId = championIdOf(me.champion)
  if (!championId) return null

  const side = (ours: boolean) => game.players
    .filter(player => !player.isMe && player.position && (player.team === me.team) === ours)
    .map(player => ({ championId: championIdOf(player.champion), position: player.position }))
    .filter((slot): slot is { championId: number, position: string } => slot.championId !== null)

  return { championId, body: { position: me.position, allies: side(true), enemies: side(false) } }
}

/**
 * The composition build's starter basket, or null when the lane's standard
 * build has to answer instead: the lane opponent was never recorded against
 * us (the build is then empty), or the sample measured no basket.
 */
export function compositionStarter(answer: CompositionBuildResponse): BuildItemSetReadModel | null {
  if (answer.matchupRequested && !answer.matchupFound) return null
  const starter = answer.build.starterItems
  return starter?.itemIds.length ? starter : null
}

/**
 * Whether the starter is behind us: the inventory holds an item that is
 * neither a consumable nor a trinket — the starter advised, another one, or
 * anything bought on a later back. Potions alone and the trinket every player
 * spawns with are not one. An item the static data does not know yet says
 * nothing either way.
 */
export function starterBought(held: number[], items: Record<number, StaticItemData>): boolean {
  return held.some((id) => {
    const tags = items[id]?.tags
    return tags !== undefined && !tags.includes('Consumable') && !tags.includes('Trinket')
  })
}

/** The starter's price: each item of the basket at its shop price, as many times as the basket lists it. */
export function starterCost(itemIds: number[], items: Record<number, StaticItemData>): number {
  return itemIds.reduce((sum, id) => sum + (items[id]?.totalGold ?? 0), 0)
}

/** A basket in one line: each item once, with how many when the basket lists it more than once — "Doran's Blade + Health Potion ×2". */
export function basketName(itemIds: number[], name: (itemId: number) => string): string {
  const counts = new Map<number, number>()
  for (const id of itemIds) counts.set(id, (counts.get(id) ?? 0) + 1)
  return [...counts].map(([id, count]) => (count > 1 ? `${name(id)} ×${count}` : name(id))).join(' + ')
}

/** What changes the answer: any player's items, and who is on which lane. */
export function nextItemSignature(game: GameState): string {
  return game.players
    .map(player => `${player.champion}:${player.position}:${player.items.map(item => item.itemId).join('.')}`)
    .join('|')
}

/**
 * Appends to `order` the items that appeared in the inventory since the last
 * reading. The game reports slots, not when an item was completed, so the
 * order is noted here as the items land — which is what lets the endpoint
 * walk the build tree edge by edge.
 */
export function noteNewItems(order: number[], held: number[]): number[] {
  const added = held.filter(id => !order.includes(id))
  return added.length === 0 ? order : [...order, ...added]
}

/**
 * Gold still to spend before `itemId` is complete, given what the inventory
 * holds — the shop's own arithmetic: a held component counts at its full
 * price, a missing one at what it costs to build from what is held.
 */
export function goldToComplete(
  itemId: number,
  held: number[],
  items: Record<number, StaticItemData>,
): number {
  const pool = [...held]
  function remaining(id: number): number {
    const index = pool.indexOf(id)
    if (index !== -1) {
      pool.splice(index, 1)
      return 0
    }
    const item = items[id]
    if (!item) return 0
    const parts = item.from ?? []
    const combine = item.totalGold - parts.reduce((sum, part) => sum + (items[part]?.totalGold ?? 0), 0)
    return Math.max(0, combine) + parts.reduce((sum, part) => sum + remaining(part), 0)
  }
  return remaining(itemId)
}

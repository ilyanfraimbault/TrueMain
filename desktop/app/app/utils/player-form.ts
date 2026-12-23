import { POSITIONS } from '#shared/utils/positions'
import type { PlayerGame } from '~/types/record'
import { RANKED_FLEX_QUEUE_ID, RANKED_SOLO_QUEUE_ID } from '#shared/utils/queues'

/**
 * The dashboard's reading of the player's recent games, per queue, champion
 * and lane. Every figure is a count, a sum or a ratio over games the client
 * listed — nothing here scores the player as a whole (no composite player
 * rating).
 */

export type QueueFilter = 'all' | 'solo' | 'flex' | 'normal' | 'aram'

export const QUEUE_FILTERS: { value: QueueFilter, label: string, queues: number[] | null }[] = [
  { value: 'all', label: 'All', queues: null },
  { value: 'solo', label: 'Solo', queues: [RANKED_SOLO_QUEUE_ID] },
  { value: 'flex', label: 'Flex', queues: [RANKED_FLEX_QUEUE_ID] },
  { value: 'normal', label: 'Normal', queues: [400, 430, 480, 490] },
  { value: 'aram', label: 'ARAM', queues: [450] },
]

export function gamesIn(games: PlayerGame[], filter: QueueFilter): PlayerGame[] {
  const queues = QUEUE_FILTERS.find(entry => entry.value === filter)?.queues
  return queues ? games.filter(game => queues.includes(game.queueId)) : games
}

/** The games that count: remakes are listed but measure nothing. */
export const counted = (games: PlayerGame[]) => games.filter(game => !game.remake)

export interface ChampionLine {
  championId: number
  /** The lane it was played on most, for its build page; null if only off the Rift. */
  position: string | null
  games: number
  wins: number
  kills: number
  deaths: number
  assists: number
}

/** The player's champions over the sample, most played first. */
export function championLines(newestFirst: PlayerGame[]): ChampionLine[] {
  const byChampion = new Map<number, PlayerGame[]>()
  for (const game of counted(newestFirst)) {
    byChampion.set(game.championId, [...(byChampion.get(game.championId) ?? []), game])
  }
  const lines = [...byChampion.entries()].map(([championId, games]) => ({
    championId,
    position: mostCommon(games.map(game => game.position)),
    games: games.length,
    wins: games.filter(game => game.win).length,
    ...sumLine(games),
  }))
  return lines.sort((a, b) => b.games - a.games || b.wins - a.wins || a.championId - b.championId)
}

function mostCommon(values: (string | null)[]): string | null {
  const counts = new Map<string, number>()
  for (const value of values) if (value) counts.set(value, (counts.get(value) ?? 0) + 1)
  return [...counts.entries()].sort((a, b) => b[1] - a[1])[0]?.[0] ?? null
}

function sumLine(games: PlayerGame[]) {
  return games.reduce(
    (sum, game) => ({ kills: sum.kills + game.kills, deaths: sum.deaths + game.deaths, assists: sum.assists + game.assists }),
    { kills: 0, deaths: 0, assists: 0 },
  )
}

export interface LaneLine {
  position: string
  games: number
  wins: number
}

/** Games and wins on each of the five lanes, in lane order — lanes never played included, at zero. */
export function laneLines(newestFirst: PlayerGame[]): LaneLine[] {
  const games = counted(newestFirst)
  return POSITIONS.map((position) => {
    const played = games.filter(game => game.position === position)
    return { position, games: played.length, wins: played.filter(game => game.win).length }
  })
}

/** The lane most of the counted games were played on; null with none placed. Ties go to lane order. */
export function mainLane(newestFirst: PlayerGame[]): string | null {
  const best = laneLines(newestFirst).reduce<LaneLine | null>((top, line) => (line.games > (top?.games ?? 0) ? line : top), null)
  return best?.position ?? null
}

/** A game's kill participation, 0..1, or null without its scoreboard. */
export const killParticipation = (game: PlayerGame) =>
  game.teamKills ? Math.min((game.kills + game.assists) / game.teamKills, 1) : null

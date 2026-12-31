import type { GamePlayer, GameState, GameTeam } from '~/types/game'
import type { LoadingPlayer } from '~/types/loading'
import type { ChampionPosition } from '#shared/utils/positions'
import { isChampionPosition, positionIndex } from '#shared/utils/positions'
import { splitRiotId } from '#shared/utils/riot-id'
import { laneRows } from '~/utils/item-value'
import { loadingLineOf } from '~/utils/player-intel'

/**
 * The Game page's board, the same from the loading screen into the game: a
 * lane per row, ours on the left. While the game loads a seat is its loading
 * line; once it runs, the game's own player with that line beside it.
 */

export interface BoardSeat {
  /** What the loading screen read of them; null when it has no line for them. */
  line: LoadingPlayer | null
  /** The player as the running game lists them; null while it loads. */
  live: GamePlayer | null
  championId: number | null
  riotId: string
  /** The role played in this game, as the client or the game names it. */
  position: string
  isMe: boolean
}

export interface BoardRow {
  key: string
  /** The lane both sides play; null in a queue without roles. */
  lane: ChampionPosition | null
  ally: BoardSeat | null
  enemy: BoardSeat | null
}

/** A lane whose two players the loading screen lists: the only rows there is a matchup to show for. */
export interface MatchupRow extends BoardRow {
  lane: ChampionPosition
  ally: BoardSeat
  enemy: BoardSeat
}

export const hasMatchup = (row: BoardRow): row is MatchupRow =>
  row.lane !== null && Boolean(row.ally?.line && row.enemy?.line)

/** The rows while the game loads, from the loading screen's roster. */
export function loadingRows(players: LoadingPlayer[]): BoardRow[] {
  const ours: GameTeam = players.find(player => player.isMe)?.team ?? 'ORDER'
  const side = (team: GameTeam) => players
    .filter(player => player.team === team)
    .sort((a, b) => positionIndex(a.position) - positionIndex(b.position))
    .map((line): BoardSeat => ({
      line,
      live: null,
      championId: line.championId,
      riotId: line.kind === 'known' ? line.riotId : '',
      position: line.position,
      isMe: line.isMe,
    }))
  const allies = side(ours)
  const enemies = side(ours === 'ORDER' ? 'CHAOS' : 'ORDER')
  return Array.from({ length: Math.max(allies.length, enemies.length) }, (_, index) =>
    boardRow(index, allies[index] ?? null, enemies[index] ?? null))
}

/** The rows of the running game, each player with the loading line that is theirs. */
export function gameRows(game: GameState, lines: LoadingPlayer[], championIdOf: (alias: string) => number | null): BoardRow[] {
  const seat = (live: GamePlayer | null): BoardSeat | null => {
    if (!live) return null
    const line = loadingLineOf(live, lines, alias => championIdOf(alias) ?? undefined)
    return {
      line,
      live,
      championId: line?.championId ?? championIdOf(live.champion),
      riotId: live.riotId,
      position: live.position || line?.position || '',
      isMe: live.isMe,
    }
  }
  return laneRows(game).map(({ ally, enemy }, index) => boardRow(index, seat(ally), seat(enemy)))
}

function boardRow(index: number, ally: BoardSeat | null, enemy: BoardSeat | null): BoardRow {
  const lane = ally && enemy && ally.position === enemy.position && isChampionPosition(ally.position) ? ally.position : null
  return { key: `${index}-${ally?.championId}-${enemy?.championId}`, lane, ally, enemy }
}

/** The row the matchup shows: the pointed one, else our own lane, else — spectating — the first. */
export function shownRow(rows: BoardRow[], pointed: string | null): MatchupRow | null {
  const lanes = rows.filter(hasMatchup)
  return lanes.find(row => row.key === pointed) ?? lanes.find(row => row.ally.isMe) ?? lanes[0] ?? null
}

/** What to call a player: their game name, else — the game gave no Riot ID — their champion's. */
export function seatName(seat: BoardSeat, championName: string): string {
  return splitRiotId(seat.riotId).gameName || championName
}

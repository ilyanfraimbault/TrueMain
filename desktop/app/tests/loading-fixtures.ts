import type { KnownPlayer, LaningForm, LoadingPlayer, PlayerForm, Read } from '~/types/loading'

/** The loading screen's players as the shell sends them, for the tests that read or draw them. */

export const PENDING = { state: 'pending' } as const
export const FAILED = { state: 'failed' } as const
export const ok = <T>(value: T): Read<T> => ({ state: 'ok', value })

export function form(overrides: Partial<PlayerForm> = {}): PlayerForm {
  return { games: 20, championGames: 0, championWins: 0, championKills: 0, championDeaths: 0, championAssists: 0, positions: [], streak: 0, recent: [], ...overrides }
}

export function laning(games: number, wins: number, gold: number | null = null): LaningForm {
  return { games, wins, measured: gold === null ? 0 : games, goldDiff15: gold, csDiff15: gold && gold / 100, xpDiff15: gold && gold / 2 }
}

export function known(overrides: Partial<KnownPlayer> = {}): KnownPlayer {
  return { kind: 'known', riotId: 'Me#EUW', championId: 103, team: 'ORDER', position: 'MIDDLE', isMe: false, form: PENDING, rank: PENDING, laning: PENDING, ...overrides }
}

export function hidden(overrides: Partial<Omit<Extract<LoadingPlayer, { kind: 'hidden' }>, 'kind'>> = {}): LoadingPlayer {
  return { kind: 'hidden', championId: 81, team: 'CHAOS', position: 'MIDDLE', isMe: false, ...overrides }
}

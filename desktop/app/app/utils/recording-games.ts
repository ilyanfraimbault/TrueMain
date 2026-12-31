import type { Clip, GameRecording, ReadyClip, RecordingLibrary } from '~/types/recordings'
import { dayLabel, localDay } from '~/utils/recording-library'

/**
 * The Recordings page's rows: one per recorded game, holding its full video and
 * the clips cut from it, with the toolbar's filters and the days they fall in.
 */
export interface LibraryGame {
  /** Stays the same once the full video is deleted, so an open row stays open. */
  key: string
  gameId: number
  queueId: number
  championId: number | null
  win: boolean | null
  kills: number | null
  deaths: number | null
  assists: number | null
  /** When the game was played. */
  atMs: number
  /** The full video; null once it was deleted, by hand or for the disk budget. */
  recording: GameRecording | null
  /** In the order of the video. */
  clips: Clip[]
}

type GameFacts = Pick<LibraryGame, 'championId' | 'win' | 'kills' | 'deaths' | 'assists'>

const known = (facts: GameFacts) => facts.championId !== null && facts.win !== null

/**
 * Every game with something left to watch, newest first. A clip goes to the
 * video it was cut from, else to its game's: an app restarted mid-game records
 * the game in two videos. A clip cut before the match history arrived holds no
 * champion or result, so a row takes them from whichever of its parts does.
 */
export function libraryGames(library: RecordingLibrary | null): LibraryGame[] {
  if (!library) return []
  const rows: LibraryGame[] = []
  const add = (part: GameFacts & { gameId: number, queueId: number }, atMs: number, recording: GameRecording | null) => {
    const twins = rows.filter(row => row.gameId === part.gameId).length
    const { gameId, queueId, championId, win, kills, deaths, assists } = part
    const row: LibraryGame = { key: twins ? `${gameId}-${twins + 1}` : String(gameId), gameId, queueId, championId, win, kills, deaths, assists, atMs, recording, clips: [] }
    rows.push(row)
    return row
  }

  for (const recording of library.games) add(recording, recording.startedAtMs, recording)
  for (const clip of library.clips) {
    const row = rows.find(entry => entry.recording && entry.recording.id === clip.recordingId)
      ?? rows.find(entry => entry.gameId === clip.gameId)
      ?? add(clip, clip.gameStartedAtMs, null)
    row.clips.push(clip)
    if (!known(row) && known(clip)) {
      const { championId, win, kills, deaths, assists } = clip
      Object.assign(row, { championId, win, kills, deaths, assists })
    }
  }
  for (const row of rows) row.clips.sort((a, b) => a.startMs - b.startMs)
  return rows.sort((a, b) => b.atMs - a.atMs)
}

/** One row per game, or every clip side by side. */
export type LibraryLayout = 'games' | 'clips'
export type LibraryResult = 'all' | 'win' | 'loss'

export interface LibraryFilters {
  layout: LibraryLayout
  search: string
  championId: number | null
  favouritesOnly: boolean
  /** Empty = every queue. */
  queues: number[]
  result: LibraryResult
}

export const EMPTY_FILTERS: LibraryFilters = {
  layout: 'games',
  search: '',
  championId: null,
  favouritesOnly: false,
  queues: [],
  result: 'all',
}

/** The filters on the game itself: its champion, its queue, its result. */
function fits(game: LibraryGame, filters: LibraryFilters): boolean {
  if (filters.championId !== null && game.championId !== filters.championId) return false
  if (filters.queues.length && !filters.queues.includes(game.queueId)) return false
  return filters.result === 'all' || game.win === (filters.result === 'win')
}

/**
 * The games the filters leave. By game, a row stays whole as soon as one of its
 * clips matches; with every clip side by side, only the matching ones stay.
 */
export function filterGames(games: LibraryGame[], filters: LibraryFilters, championName: (id: number) => string): LibraryGame[] {
  const needle = filters.search.trim().toLowerCase()
  const shown: LibraryGame[] = []
  for (const game of games) {
    if (!fits(game, filters)) continue
    const named = !needle || (game.championId !== null && championName(game.championId).toLowerCase().includes(needle))
    const clips = game.clips.filter(clip =>
      (!filters.favouritesOnly || clip.favorite) && (named || clip.title.toLowerCase().includes(needle)))
    if (filters.layout === 'clips') {
      if (clips.length) shown.push({ ...game, clips })
    }
    else if (clips.length || (named && !filters.favouritesOnly)) shown.push(game)
  }
  return shown
}

export interface LibraryDay {
  key: string
  label: string
  games: LibraryGame[]
}

/** The (already ordered) games cut into days. */
export function gameDays(games: LibraryGame[]): LibraryDay[] {
  const days = new Map<string, LibraryDay>()
  for (const game of games) {
    const key = localDay(game.atMs)
    const day = days.get(key) ?? { key, label: dayLabel(game.atMs), games: [] }
    day.games.push(game)
    days.set(key, day)
  }
  return [...days.values()]
}

/** What the row says of the game's end: its result, or why there is none to read. */
export function gameOutcome(game: Pick<LibraryGame, 'win' | 'recording'>): string {
  if (game.recording?.status === 'recording') return 'Recording'
  if (game.win !== null) return game.win ? 'Victory' : 'Defeat'
  return game.recording?.status === 'processing' ? 'Just ended' : 'No result'
}

/** "Ahri · Victory"; the outcome alone while the champion is unknown. */
export function gameTitle(game: LibraryGame, championName: (id: number) => string): string {
  const outcome = gameOutcome(game)
  return game.championId ? `${championName(game.championId)} · ${outcome}` : outcome
}

/**
 * What to read a final recording's data again on: null until it is final, then
 * its id and its result, which can come after it.
 */
export function finalKey(recording: Pick<GameRecording, 'id' | 'status' | 'win'> | null): string | null {
  return recording?.status === 'ready' ? `${recording.id}:${recording.win}` : null
}

/** The player already has this play: one of the clips cut from the same video holds it. */
export function hasPlay(clips: Pick<Clip, 'startMs' | 'endMs'>[], ready: Pick<ReadyClip, 'momentMs'>): boolean {
  return clips.some(clip => clip.startMs <= ready.momentMs && ready.momentMs <= clip.endMs)
}

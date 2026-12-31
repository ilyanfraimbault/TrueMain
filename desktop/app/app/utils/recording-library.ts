import type { Clip, ClipVideo, GameRecording, RecordingLibrary, RecordingResolution } from '~/types/recordings'
import { formatKda } from '#shared/utils/kda'

/**
 * Full games and clips as one kind of card, and how the recordings are worded.
 * The page's rows are `recording-games.ts`.
 */

export interface LibraryItem {
  kind: 'game' | 'clip'
  id: string
  gameId: number
  queueId: number
  championId: number | null
  win: boolean | null
  kills: number | null
  deaths: number | null
  assists: number | null
  title: string
  /** When the game was played: what a card's "how long ago" and its day are measured from. */
  atMs: number
  durationMs: number | null
  /** A favourite clip; a full game has no favourite. */
  favorite: boolean
  videoPath: string
  thumbnailPath: string | null
  sizeBytes: number
  /** Where it plays from; a full game is always its own file. */
  video: ClipVideo
}

export const gameItem = (game: GameRecording): LibraryItem => ({
  kind: 'game',
  id: game.id,
  gameId: game.gameId,
  queueId: game.queueId,
  championId: game.championId,
  win: game.win,
  kills: game.kills,
  deaths: game.deaths,
  assists: game.assists,
  title: 'Full game',
  atMs: game.startedAtMs,
  durationMs: game.durationMs,
  favorite: false,
  videoPath: game.videoPath,
  thumbnailPath: game.thumbnailPath,
  sizeBytes: game.sizeBytes,
  video: { kind: 'local' },
})

export const clipItem = (clip: Clip): LibraryItem => ({
  kind: 'clip',
  id: clip.id,
  gameId: clip.gameId,
  queueId: clip.queueId,
  championId: clip.championId,
  win: clip.win,
  kills: clip.kills,
  deaths: clip.deaths,
  assists: clip.assists,
  title: clip.title,
  atMs: clip.gameStartedAtMs,
  durationMs: clip.durationMs,
  favorite: clip.favorite,
  videoPath: clip.videoPath,
  thumbnailPath: clip.thumbnailPath,
  sizeBytes: clip.sizeBytes,
  video: clip.video,
})

/** What deleting a clip does, by where it plays from. */
export function clipDeleteDescription(title: string, video: ClipVideo): string {
  switch (video.kind) {
    case 'local':
    case 'both': return `"${title}" is removed from your disk.`
    case 'youtube': return `"${title}" leaves your recordings; the video stays on YouTube.`
    case 'missing': return `"${title}" leaves your recordings; its video is already gone.`
  }
}

/** Why the page has nothing to list (`RecordingsEmpty`). */
export type RecordingsEmptyReason = 'unavailable' | 'permission' | 'unsupported' | 'missing' | 'off' | 'nothing' | 'no-clips' | 'no-match'

/**
 * The dashboard's latest clips: the most recently saved first. A game's
 * marked moments are saved together, so the game, then the moment, settle a tie.
 */
export function latestClips(library: RecordingLibrary | null, count: number): LibraryItem[] {
  if (!library) return []
  return [...library.clips]
    .sort((a, b) => b.createdAtMs - a.createdAtMs || b.gameStartedAtMs - a.gameStartedAtMs || b.startMs - a.startMs)
    .slice(0, count)
    .map(clipItem)
}

/** The favourite clips, for the Favorites page: the most recently saved first, as the library lists them. */
export function favouriteClips(library: RecordingLibrary | null): Clip[] {
  return library?.clips.filter(clip => clip.favorite) ?? []
}

const dayFormatter = new Intl.DateTimeFormat('en-GB', { weekday: 'long', day: 'numeric', month: 'short' })
const yearFormatter = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })

/** The day a game falls in, on this computer's clock. */
export function localDay(ms: number): string {
  const date = new Date(ms)
  return `${date.getFullYear()}-${date.getMonth() + 1}-${date.getDate()}`
}

/** "Today", "Yesterday", "Monday 28 Sept", "3 Mar 2025". */
export function dayLabel(ms: number, now = Date.now()): string {
  if (localDay(ms) === localDay(now)) return 'Today'
  if (localDay(ms) === localDay(now - 86_400_000)) return 'Yesterday'
  return new Date(ms).getFullYear() === new Date(now).getFullYear()
    ? dayFormatter.format(ms)
    : yearFormatter.format(ms)
}

/** "1 clip", "3 clips". */
export const countLabel = (count: number, one: string) => `${count} ${one}${count === 1 ? '' : 's'}`

/** "2.5 GB", "740 MB". */
export function formatBytes(bytes: number): string {
  const gb = bytes / 1_000_000_000
  if (gb >= 1) return `${gb.toFixed(1)} GB`
  return `${Math.max(0, Math.round(bytes / 1_000_000))} MB`
}

/** "12 / 3 / 16" and "9.33 KDA" (or "Perfect"), when the game's line is known. */
export function recordingKda(item: { kills: number | null, deaths: number | null, assists: number | null }) {
  const { kills, deaths, assists } = item
  if (kills === null || deaths === null || assists === null) return null
  return { line: `${kills} / ${deaths} / ${assists}`, ratio: formatKda({ kills, deaths, assists }) }
}

export const RESOLUTION_LABELS: Record<RecordingResolution, string> = {
  'native': 'Native',
  '1440p': '1440p',
  '1080p': '1080p',
  '720p': '720p',
}

/** "Show in Finder" on a Mac, "Show in Explorer" elsewhere. */
export function revealLabel(): string {
  const platform = typeof navigator === 'undefined' ? '' : navigator.userAgent
  return /Mac/i.test(platform) ? 'Show in Finder' : 'Show in Explorer'
}

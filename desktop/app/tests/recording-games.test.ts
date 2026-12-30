import { describe, expect, it } from 'vitest'
import type { Clip, GameRecording } from '../app/types/recordings'
import { EMPTY_FILTERS, filterGames, gameDays, gameOutcome, gameTitle, hasPlay, libraryGames } from '../app/utils/recording-games'
import { devLibrary, devReadyClips } from '../app/fixtures/recordings'

const NOW = new Date(2026, 11, 30, 18).getTime()
const fixture = () => {
  const { games, clips } = devLibrary(NOW)
  return { games, clips, usedBytes: 0, budgetBytes: 0, folder: '/r' }
}
const names: Record<number, string> = { 103: 'Ahri', 238: 'Zed', 134: 'Syndra' }
const nameOf = (id: number) => names[id] ?? 'Unknown'

describe('libraryGames', () => {
  it('makes one row per game with something left, newest first, its clips in the order of the video', () => {
    const library = fixture()
    const rows = libraryGames(library)
    expect(rows.map(row => row.gameId)).toEqual([...new Set([...library.games, ...library.clips].map(({ gameId }) => gameId))]
      .sort((a, b) => rows.find(row => row.gameId === b)!.atMs - rows.find(row => row.gameId === a)!.atMs))
    expect(rows.flatMap(row => row.clips)).toHaveLength(library.clips.length)
    for (const row of rows) {
      expect(row.recording || row.clips.length).toBeTruthy()
      expect(row.clips.map(clip => clip.startMs)).toEqual(row.clips.map(clip => clip.startMs).toSorted((a, b) => a - b))
    }
    expect(libraryGames(null)).toEqual([])
  })

  it('keeps a game under the same key once its full video is gone', () => {
    const library = fixture()
    const withClips = library.games.find(game => library.clips.some(clip => clip.recordingId === game.id))!
    const before = libraryGames(library).find(row => row.recording?.id === withClips.id)!
    const after = libraryGames({
      ...library,
      games: library.games.filter(game => game !== withClips),
      clips: library.clips.map(clip => (clip.recordingId === withClips.id ? { ...clip, recordingId: null } : clip)),
    }).find(row => row.gameId === withClips.gameId)!
    expect(after.key).toBe(before.key)
    expect(after.recording).toBeNull()
    expect(after.clips).toHaveLength(before.clips.length)
  })

  it('gives each video of a game recorded twice its own row and clips, and a clip\'s result to a game without one', () => {
    const library = fixture()
    const clip = library.clips.find(entry => entry.recordingId)!
    const first = library.games.find(game => game.id === clip.recordingId)!
    const blank: GameRecording = { ...first, id: 'second', championId: null, win: null, kills: null, deaths: null, assists: null }
    const rows = libraryGames({ ...library, games: [first, blank], clips: [{ ...clip, recordingId: 'second' }] })
    expect(new Set(rows.map(row => row.key)).size).toBe(2)
    expect(rows.find(row => row.recording?.id === 'second')).toMatchObject({ championId: clip.championId, win: clip.win, clips: [{ id: clip.id }] })
  })
})

describe('filterGames', () => {
  const rows = libraryGames(fixture())
  const filter = (over: object) => filterGames(rows, { ...EMPTY_FILTERS, ...over }, nameOf)

  it('keeps a whole row for one matching clip, and only the matching clips side by side', () => {
    const search = 'first dragon'
    const [row, ...others] = filter({ search })
    expect(others).toEqual([])
    expect(row!.clips.length).toBeGreaterThan(1)
    expect(filter({ search, layout: 'clips' }).flatMap(game => game.clips.map(clip => clip.title))).toEqual(['First dragon'])
  })

  it('filters on the champion by name or by pick, the queue, the result and the favourites', () => {
    expect(new Set(filter({ search: 'zed' }).map(row => row.championId))).toEqual(new Set([238]))
    expect(new Set(filter({ championId: 103 }).map(row => row.championId))).toEqual(new Set([103]))
    expect(new Set(filter({ queues: [440] }).map(row => row.queueId))).toEqual(new Set([440]))
    expect(filter({ result: 'loss' }).every(row => row.win === false)).toBe(true)
    expect(filter({ favouritesOnly: true }).every(row => row.clips.some(clip => clip.favorite))).toBe(true)
    expect(filter({ favouritesOnly: true, layout: 'clips' }).flatMap(row => row.clips).every(clip => clip.favorite)).toBe(true)
  })

  it('lists no game without a clip when every clip is side by side', () => {
    expect(filter({ layout: 'clips' }).every(row => row.clips.length > 0)).toBe(true)
  })
})

describe('the wording', () => {
  it('cuts the rows into days, in order', () => {
    const rows = libraryGames(fixture())
    const days = gameDays(rows)
    expect(days.flatMap(day => day.games)).toEqual(rows)
    expect(new Set(days.map(day => day.key)).size).toBe(days.length)
  })

  it('says how a game ended, or why it cannot', () => {
    const status = (value: GameRecording['status']) => ({ win: null, recording: { status: value } as GameRecording })
    expect(gameOutcome({ win: true, recording: null })).toBe('Victory')
    expect(gameOutcome({ win: false, recording: null })).toBe('Defeat')
    expect(gameOutcome(status('recording'))).toBe('Recording')
    expect(gameOutcome(status('processing'))).toBe('Just ended')
    expect(gameOutcome({ win: null, recording: null })).toBe('No result')
    const [row] = libraryGames(fixture()).filter(entry => entry.win && entry.championId === 103)
    expect(gameTitle(row!, nameOf)).toBe('Ahri · Victory')
    expect(gameTitle({ ...row!, championId: null }, nameOf)).toBe('Victory')
  })

  it('knows a play already among the clips by the moment they hold', () => {
    const game = fixture().games.find(entry => devReadyClips(entry).length)!
    const play = devReadyClips(game)[0]!
    const clip = (startMs: number, endMs: number) => [{ startMs, endMs } as Clip]
    expect(hasPlay(clip(play.momentMs - 1, play.momentMs + 1), play)).toBe(true)
    expect(hasPlay(clip(play.momentMs + 1, play.momentMs + 2), play)).toBe(false)
    expect(hasPlay([], play)).toBe(false)
  })
})

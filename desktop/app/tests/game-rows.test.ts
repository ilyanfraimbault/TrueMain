import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { effectScope, nextTick, reactive, ref, type EffectScope } from 'vue'
import { useGameRows } from '../app/composables/useGameRows'
import { devLibrary } from '../app/fixtures/recordings'
import type { RecordingLibrary } from '../app/types/recordings'
import { stubReactivity, stubUseState } from './nuxt-stubs'

// One page at a time: its watchers stop with the test.
let page: EffectScope
const openPage = () => page.run(useGameRows)!

const library = ref<RecordingLibrary | null>(null)
const route = reactive<{ query: Record<string, string> }>({ query: {} })
const full = (): RecordingLibrary => ({ ...devLibrary(), usedBytes: 0, budgetBytes: 0, folder: '/r' })

beforeEach(() => {
  page = effectScope()
  stubReactivity()
  stubUseState()
  library.value = full()
  route.query = {}
  vi.stubGlobal('useRecordings', () => ({ library }))
  vi.stubGlobal('useChampionStatics', () => ({ nameOf: () => 'Ahri' }))
  vi.stubGlobal('useRoute', () => route)
  vi.stubGlobal('useRouter', () => ({ replace: (to: { query: Record<string, string> }) => (route.query = to.query) }))
})
afterEach(() => {
  page.stop()
  vi.unstubAllGlobals()
})

describe('useGameRows', () => {
  it('unfolds one row at a time on its full game, without playing', () => {
    const rows = openPage()
    const [first, second] = rows.games.value
    rows.toggle(first!.key)
    rows.toggle(second!.key)
    expect(rows.open.value).toEqual({ key: second!.key, clipId: null })
    expect(rows.autoplay.value).toBe(false)
    rows.toggle(second!.key)
    expect(rows.open.value).toBeNull()
  })

  it('plays a clip picked among all of them in its game\'s row', () => {
    const rows = openPage()
    rows.filters.value = { ...rows.filters.value, layout: 'clips' }
    const game = rows.shown.value[0]!
    rows.playInRow(game.key, game.clips[0]!.id)
    expect(rows.filters.value.layout).toBe('games')
    expect(rows.open.value).toEqual({ key: game.key, clipId: game.clips[0]!.id })
    expect(rows.autoplay.value).toBe(true)
  })

  it('opens the clip, the recording or the game another page asks for, then clears the query', async () => {
    const rows = openPage()
    const game = rows.games.value.find(entry => entry.recording && entry.clips.length)!
    rows.filters.value = { ...rows.filters.value, search: 'nothing like it' }

    route.query = { clip: game.clips[0]!.id }
    await nextTick()
    expect(rows.open.value).toEqual({ key: game.key, clipId: game.clips[0]!.id })
    expect(rows.autoplay.value).toBe(true)
    expect(rows.filters.value.search).toBe('')
    expect(route.query).toEqual({})

    rows.open.value = null
    route.query = { recording: game.recording!.id }
    await nextTick()
    expect(rows.open.value).toEqual({ key: game.key, clipId: null })

    route.query = { game: String(game.gameId) }
    await nextTick()
    expect(rows.open.value?.key).toBe(game.key)
    expect(route.query).toEqual({})
  })

  it('waits for a recording the library does not hold yet', async () => {
    const held = full()
    library.value = null
    route.query = { recording: held.games[0]!.id }
    const rows = openPage()
    expect(rows.open.value).toBeNull()
    library.value = held
    await nextTick()
    expect(rows.open.value).not.toBeNull()
  })

  it('lists every clip on request', () => {
    route.query = { layout: 'clips' }
    expect(openPage().filters.value.layout).toBe('clips')
    expect(route.query).toEqual({})
  })
})

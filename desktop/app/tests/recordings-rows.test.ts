import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { onBeforeUnmount, onMounted, reactive, ref, useId } from 'vue'
import type { RecordingLibrary, RecordingStatus } from '../app/types/recordings'
import { devWinProbability } from '../app/fixtures/recording-win-probability'
import { devLibrary, devSettings, devStatus } from '../app/fixtures/recordings'
import { EMPTY_FILTERS, libraryGames } from '../app/utils/recording-games'
import { scrollToElement } from '../app/utils/scroll'
import { useGameCurve } from '../app/composables/useGameCurve'
import { useGameRows } from '../app/composables/useGameRows'
import { useRecordingSelection } from '../app/composables/useRecordingSelection'
import RecordingsPage from '../app/pages/recordings/index.vue'
import RecordingsClipCard from '../app/components/recordings/RecordingsClipCard.vue'
import RecordingsDeleteGame from '../app/components/recordings/RecordingsDeleteGame.vue'
import RecordingsGameContent from '../app/components/recordings/RecordingsGameContent.vue'
import RecordingsGameRow from '../app/components/recordings/RecordingsGameRow.vue'
import RecordingsPick from '../app/components/recordings/RecordingsPick.vue'
import RecordingsSelectionBar from '../app/components/recordings/RecordingsSelectionBar.vue'
import RecordingsStill from '../app/components/recordings/RecordingsStill.vue'
import RecordingsThumb from '../app/components/recordings/RecordingsThumb.vue'
import RecordingsTick from '../app/components/recordings/RecordingsTick.vue'
import { stubReactivity, stubUseState } from './nuxt-stubs'
import { uiStubs } from './nuxt-ui-stubs'

// The Recordings page outside Nuxt, over the dev library: its own components are
// the real ones, the player and Nuxt UI stand-ins.
const library = ref<RecordingLibrary | null>(null)
const status = ref<RecordingStatus | null>(null)
const calls = {
  load: vi.fn(async () => {}),
  getWinProbability: vi.fn(async (id: string) => devWinProbability(library.value!.games.find(game => game.id === id)!.gameId, 1_969_000)),
  updateClip: vi.fn(async () => {}),
  deleteClip: vi.fn(async () => {}),
  deleteRecording: vi.fn(async () => true),
  releaseGame: vi.fn(async () => {}),
  reveal: vi.fn(),
  requestPermission: vi.fn(),
  deleteItems: vi.fn(async () => []),
  favouriteItems: vi.fn(async () => []),
}

const global = {
  components: {
    RecordingsClipCard, RecordingsDeleteGame, RecordingsGameContent, RecordingsGameRow, RecordingsPick,
    RecordingsSelectionBar, RecordingsStill, RecordingsThumb, RecordingsTick,
  },
  stubs: {
    ...uiStubs,
    ChampionPortrait: true,
    RecapPlayer: { name: 'RecapPlayer', props: ['src', 'autoplay', 'saved', 'winProbability'], template: '<div class="player" :data-src="src" :data-autoplay="autoplay"><slot name="label" /></div>', methods: { pause() {} } },
    RecordingsYoutubePlayer: { template: '<div class="youtube" />' },
    RecordingsPublish: true,
    RecordingsDeleteVideo: true,
    RecordingsSettings: true,
    RecordingsToolbar: { props: ['filters', 'shown'], emits: ['update:filters'], template: '<div class="toolbar">{{ shown }}</div>' },
    RecordingsEmpty: { props: ['reason'], template: '<div class="empty">{{ reason }}</div>' },
    RecordingsEditor: { props: ['recording', 'clipId'], emits: ['closed'], template: '<div class="editor" :data-recording="recording.id" :data-clip="clipId" />' },
    RecordingsConfirm: {
      props: ['open', 'title', 'description', 'confirmLabel'],
      emits: ['confirm', 'update:open'],
      template: '<div v-if="open" class="confirm">{{ description }}<button class="confirm-button" @click="$emit(\'confirm\')">{{ confirmLabel }}</button></div>',
    },
  },
}

beforeEach(() => {
  for (const call of Object.values(calls)) call.mockClear()
  library.value = { ...devLibrary(), usedBytes: 4_900_000_000, budgetBytes: 20_000_000_000, folder: '/r' }
  status.value = devStatus('ready')
  stubReactivity()
  stubUseState()
  Element.prototype.scrollIntoView = vi.fn()
  for (const [name, value] of Object.entries({
    onMounted, onBeforeUnmount, useId, useGameCurve, useGameRows, useRecordingSelection, scrollToElement,
    useRoute: () => reactive({ query: {} }),
    useRouter: () => ({ replace: vi.fn() }),
    useChampionStatics: () => ({ nameOf: () => 'Ahri', aliasOf: () => 'Ahri' }),
    splashOfAlias: (alias: string) => `/splash/${alias}.jpg`,
    useClipPublish: () => ({ openVideo: vi.fn() }),
    useRecordings: () => ({ library, status, settings: ref(devSettings()), loadState: ref('ready'), fileSrc: (path: string | null) => path, ...calls }),
  })) vi.stubGlobal(name, value)
})
afterEach(() => vi.unstubAllGlobals())

const games = () => libraryGames(library.value)
const whole = () => games().find(game => game.recording?.status === 'ready' && game.clips.length)!
const button = (wrapper: ReturnType<typeof mount>, text: string) => wrapper.findAll('button').find(entry => entry.text() === text)!

describe('the Recordings page', () => {
  it('lists the games, unfolds one on its full game, and plays the clip picked under it', async () => {
    const wrapper = mount(RecordingsPage, { global })
    const rows = () => wrapper.findAll('[aria-expanded]')
    expect(rows()).toHaveLength(games().length)
    expect(wrapper.find('.player').exists()).toBe(false)

    const game = whole()
    const index = games().findIndex(entry => entry.key === game.key)
    await rows()[index]!.trigger('click')
    expect(wrapper.get('.player').attributes()).toMatchObject({ 'data-src': game.recording!.videoPath, 'data-autoplay': 'false' })
    expect(wrapper.get('[aria-label="Play the full game"]').attributes('aria-pressed')).toBe('true')

    await wrapper.get(`[aria-label="Play ${game.clips[0]!.title}"]`).trigger('click')
    expect(wrapper.get('.player').attributes()).toMatchObject({ 'data-src': game.clips[0]!.videoPath, 'data-autoplay': 'true' })
    expect(wrapper.get('[aria-label="Play the full game"]').attributes('aria-pressed')).toBe('false')

    await rows()[index]!.trigger('keydown.enter')
    expect(wrapper.find('.player').exists()).toBe(false)
  })

  it('opens the editor on the full game or on a clip, and closes it with the recording', async () => {
    const wrapper = mount(RecordingsPage, { global })
    const game = whole()
    await wrapper.findAll('[aria-expanded]')[games().findIndex(entry => entry.key === game.key)]!.trigger('click')
    await wrapper.findAll('button').find(entry => entry.attributes('aria-label') === 'Edit this clip')!.trigger('click')
    expect(wrapper.get('.editor').attributes()).toMatchObject({ 'data-recording': game.recording!.id, 'data-clip': game.clips[0]!.id })

    library.value = { ...library.value!, games: library.value!.games.filter(entry => entry.id !== game.recording!.id) }
    await flushPromises()
    expect(wrapper.find('.editor').exists()).toBe(false)

    library.value = { ...library.value!, games: [...library.value!.games, game.recording!] }
    await flushPromises()
    expect(wrapper.find('.editor').exists()).toBe(false)
  })

  it('picks full games only, by the row', async () => {
    const wrapper = mount(RecordingsPage, { global })
    await button(wrapper, 'Select').trigger('click')
    const rows = wrapper.findAll('[aria-label^="Select the full game"]')
    expect(rows).toHaveLength(library.value!.games.length)
    await rows[0]!.trigger('click')
    expect(wrapper.text()).toContain('1 selected')
    expect(button(wrapper, 'Favourite')).toBeUndefined()
  })

  it('says why there is nothing to list', async () => {
    library.value = { ...library.value!, clips: [] }
    const wrapper = mount(RecordingsPage, { global })
    wrapper.findComponent('.toolbar').vm.$emit('update:filters', { ...EMPTY_FILTERS, layout: 'clips' })
    await flushPromises()
    expect(wrapper.get('.empty').text()).toBe('no-clips')

    library.value = { ...library.value!, games: [], clips: [] }
    expect(mount(RecordingsPage, { global }).get('.empty').text()).toBe('nothing')
    status.value = devStatus('permission')
    expect(mount(RecordingsPage, { global }).get('.empty').text()).toBe('permission')
  })
})

describe('RecordingsGameContent', () => {
  const show = (game = whole(), clipId: string | null = null) =>
    mount(RecordingsGameContent, { props: { game, clipId, autoplay: false, editing: false }, global })

  it('draws the game on the full video, its clips and its curve with it, and a clip on its own', async () => {
    const wrapper = show()
    await flushPromises()
    const player = () => wrapper.getComponent({ name: 'RecapPlayer' })
    expect(player().props('winProbability').curve.length).toBeGreaterThan(0)
    expect(player().props('saved').map((clip: { id: string }) => clip.id)).toEqual(whole().clips.map(clip => clip.id))
    await wrapper.setProps({ clipId: whole().clips[0]!.id })
    expect(player().props()).toMatchObject({ winProbability: null, saved: [] })

    calls.getWinProbability.mockClear()
    const game = whole()
    await wrapper.setProps({ clipId: null, game: { ...game, recording: { ...game.recording!, win: !game.recording!.win } } })
    expect(calls.getWinProbability).toHaveBeenCalledOnce()
  })

  it('says a video just recorded is ready while its result is awaited', () => {
    const waiting = games().find(game => game.recording?.status === 'processing')!
    const text = show(waiting).text()
    expect(text).toContain('Video ready to watch and edit.')
    expect(text).toContain('No clip from this game yet.')
  })

  it('deletes the full game behind a confirmation that says its clips stay', async () => {
    const game = whole()
    const wrapper = show(game)
    await button(wrapper, 'Delete full game').trigger('click')
    expect(wrapper.get('.confirm').text()).toContain(`Your ${game.clips.length} clips from it stay.`)
    await wrapper.get('.confirm-button').trigger('click')
    expect(calls.deleteRecording).toHaveBeenCalledWith(game.recording!.id)
  })

  it('offers to stop keeping a game kept out of the budget', async () => {
    const game = whole()
    const wrapper = show({ ...game, recording: { ...game.recording!, kept: true } })
    await button(wrapper, 'Stop keeping').trigger('click')
    expect(calls.releaseGame).toHaveBeenCalledWith(game.recording!.id)
    expect(button(show({ ...game, recording: { ...game.recording!, kept: false } }), 'Stop keeping')).toBeUndefined()
  })

  it('plays a clip in place of a full game that is gone, from YouTube when only there', () => {
    const gone = games().find(game => !game.recording && game.clips[0]!.video.kind === 'local')!
    expect(show(gone).get('.player').attributes('data-src')).toBe(gone.clips[0]!.videoPath)
    const online = games().flatMap(game => game.clips.map(clip => ({ game, clip }))).find(({ clip }) => clip.video.kind === 'youtube')!
    expect(show(online.game, online.clip.id).find('.youtube').exists()).toBe(true)
    const missing = games().flatMap(game => game.clips.map(clip => ({ game, clip }))).find(({ clip }) => clip.video.kind === 'missing')!
    expect(show(missing.game, missing.clip.id).text()).toContain('no longer on this PC')
  })
})

describe('RecordingsClipCard', () => {
  const clip = () => whole().clips[0]!
  const show = (props: object = {}) => mount(RecordingsClipCard, { props: { clip: clip(), ...props }, global })

  it('plays on a click, and renames in place', async () => {
    const wrapper = show()
    await wrapper.get('[aria-label^="Play"]').trigger('click')
    expect(wrapper.emitted('play')).toHaveLength(1)

    await button(wrapper, 'Rename').trigger('click')
    await wrapper.get('input').setValue('  The one  ')
    await wrapper.get('input').trigger('keydown.enter')
    expect(calls.updateClip).toHaveBeenCalledExactlyOnceWith(clip().id, { title: 'The one' })
  })

  it('favourites and deletes, and only offers its range while the full game is there', async () => {
    const wrapper = show({ editable: false })
    expect(wrapper.find('[aria-label="Edit this clip"]').exists()).toBe(false)
    await wrapper.get('[aria-label$="favourites"]').trigger('click')
    expect(calls.updateClip).toHaveBeenCalledWith(clip().id, { favorite: !clip().favorite })
    await button(wrapper, 'Delete clip').trigger('click')
    await wrapper.get('.confirm-button').trigger('click')
    expect(calls.deleteClip).toHaveBeenCalledWith(clip().id)
  })

  it('only picks the clip in selection mode, Shift passed on', async () => {
    const wrapper = show({ selectable: true, selected: true })
    expect(wrapper.find('.menu').exists()).toBe(false)
    const pick = wrapper.get('[aria-label^="Select"]')
    expect(pick.attributes('aria-pressed')).toBe('true')
    await pick.trigger('click', { shiftKey: true })
    expect(wrapper.emitted('toggle')).toEqual([[true]])
    expect(wrapper.emitted('play')).toBeUndefined()
  })
})

describe('RecordingsStill', () => {
  it('falls back on the champion\'s splash, then on an icon', async () => {
    const wrapper = mount(RecordingsStill, { props: { thumbnailPath: '/a.jpg', championId: 103 }, global })
    expect(wrapper.get('img').attributes('src')).toBe('/a.jpg')
    await wrapper.get('img').trigger('error')
    expect(wrapper.get('img').attributes('src')).toBe('/splash/Ahri.jpg')
    await wrapper.setProps({ championId: null })
    expect(wrapper.find('img').exists()).toBe(false)
  })
})

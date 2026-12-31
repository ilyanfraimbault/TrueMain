import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, onMounted, ref } from 'vue'
import RecapHeaderBar from '#common/components/recap/RecapHeaderBar.vue'
import type { RecordingLibrary } from '../app/types/recordings'
import { devLibrary, devReadyClips } from '../app/fixtures/recordings'
import { libraryGames } from '../app/utils/recording-games'
import { useGameCurve } from '../app/composables/useGameCurve'
import { useReadyClips } from '../app/composables/useReadyClips'
import { useRecapDrafts } from '../app/composables/useRecapDrafts'
import RecapHeader from '../app/components/recap/RecapHeader.vue'
import RecordingsDeleteGame from '../app/components/recordings/RecordingsDeleteGame.vue'
import RecordingsEditor from '../app/components/recordings/RecordingsEditor.vue'
import RecordingsEditorBody from '../app/components/recordings/RecordingsEditorBody.vue'
import { stubReactivity, stubUseState } from './nuxt-stubs'
import { uiStubs } from './nuxt-ui-stubs'

// The editor's dialog outside Nuxt: the player and the side panel stand-ins that
// record what they are asked.
const player = { seek: vi.fn(), playRange: vi.fn(), jumpTo: vi.fn(), exitFullscreen: vi.fn(async () => {}) }
const immersive = ref(false)
const RecapPlayer = defineComponent({
  setup(_, { expose }) {
    expose({ ...player, immersive, currentMs: ref(0) })
    return () => h('div', { class: 'player' })
  },
})
const RecapSidePanel = defineComponent({
  name: 'RecapSidePanel',
  props: ['drafts', 'saved', 'ready', 'readyEmpty'],
  emits: ['playReady', 'addReady', 'play', 'adjust'],
  template: '<aside><slot v-for="clip in ready" :key="clip.key" name="still" :clip="clip" /></aside>',
})

const shell = {
  getReadyClips: vi.fn(),
  getWinProbability: vi.fn(async () => null),
  saveClip: vi.fn(async () => null),
  deleteRecording: vi.fn(async () => true),
  reveal: vi.fn(),
}

const global = {
  components: { RecapHeader, RecapHeaderBar, RecapPlayer, RecapSidePanel, RecordingsDeleteGame, RecordingsEditorBody },
  stubs: {
    ...uiStubs,
    ChampionPortrait: true,
    RecordingsConfirm: { props: ['open'], emits: ['confirm'], template: '<button v-if="open" class="confirm-button" @click="$emit(\'confirm\')" />' },
  },
}

const rows = () => libraryGames({ ...devLibrary(), usedBytes: 0, budgetBytes: 0, folder: '/r' } as RecordingLibrary)
const withProposal = () => rows().find(game => game.recording?.status === 'ready' && game.clips.length && devReadyClips(game.recording).length > 1)!

beforeEach(() => {
  for (const mock of [...Object.values(player), ...Object.values(shell)]) mock.mockClear()
  immersive.value = false
  stubReactivity()
  stubUseState()
  shell.getReadyClips.mockImplementation(async (id: string) => devReadyClips(rows().find(game => game.recording?.id === id)!.recording!))
  for (const [name, value] of Object.entries({
    onMounted, useGameCurve, useReadyClips, useRecapDrafts,
    useRecordings: () => ({ fileSrc: (path: string | null) => path, ...shell }),
    useChampionStatics: () => ({ nameOf: () => 'Ahri' }),
  })) vi.stubGlobal(name, value)
})
afterEach(() => {
  document.body.innerHTML = ''
  vi.unstubAllGlobals()
})

async function open(game = withProposal(), clipId: string | null = null) {
  const wrapper = mount(RecordingsEditor, { props: { game, recording: game.recording!, clipId }, global, attachTo: document.body })
  await flushPromises()
  return wrapper
}
const panel = (wrapper: Awaited<ReturnType<typeof open>>) => wrapper.getComponent(RecapSidePanel)

describe('RecordingsEditor', () => {
  it('names the game, and closes from its header', async () => {
    const wrapper = await open()
    expect(wrapper.get('h2').text()).toBe('Ahri · Victory')
    await wrapper.get('[aria-label="Close the editor"]').trigger('click')
    expect(wrapper.find('[role="dialog"]').exists()).toBe(false)
  })

  it('opens on a clip\'s range, ready to move', async () => {
    const game = withProposal()
    const clip = game.clips[0]!
    const wrapper = await open(game, clip.id)
    expect(player.seek).toHaveBeenCalledWith(clip.startMs)
    expect(panel(wrapper).props('drafts')).toMatchObject([{ replaces: clip.id, startMs: clip.startMs, endMs: clip.endMs }])
  })

  it('proposes the game\'s plays, plays one and adds it as the shell framed it', async () => {
    const game = withProposal()
    const wrapper = await open(game)
    const ready = panel(wrapper).props('ready') as { key: string, title: string, startMs: number, endMs: number, added: boolean }[]
    expect(ready).toHaveLength(devReadyClips(game.recording!).length)
    expect(wrapper.findAll('video')).toHaveLength(ready.length)
    const proposal = ready.find(clip => !clip.added)!

    panel(wrapper).vm.$emit('playReady', proposal.key)
    expect(player.playRange).toHaveBeenCalledWith(proposal.startMs, proposal.endMs)
    panel(wrapper).vm.$emit('addReady', proposal.key)
    panel(wrapper).vm.$emit('addReady', proposal.key)
    expect(shell.saveClip).toHaveBeenCalledExactlyOnceWith(game.recording!.id, proposal.startMs, proposal.endMs, proposal.title)
  })

  it('asks for the plays once the game is final', async () => {
    const game = withProposal()
    const waiting = { ...game, recording: { ...game.recording!, status: 'processing' as const } }
    const wrapper = await open(waiting)
    expect(shell.getReadyClips).not.toHaveBeenCalled()
    expect(panel(wrapper).props('readyEmpty')).toBe('They come with the result.')
    await wrapper.setProps({ game, recording: game.recording! })
    await flushPromises()
    expect(panel(wrapper).props('ready')).not.toHaveLength(0)
  })

  it('answers Esc with full screen, then a name being typed, then closing', async () => {
    const wrapper = await open()
    const { onEscapeKeyDown } = wrapper.getComponent(uiStubs.UModal as never).props('content') as { onEscapeKeyDown: (event: KeyboardEvent) => void }
    const escape = () => {
      const event = new KeyboardEvent('keydown', { key: 'Escape', cancelable: true })
      onEscapeKeyDown(event)
      return event.defaultPrevented
    }
    immersive.value = true
    expect(escape()).toBe(true)
    expect(player.exitFullscreen).toHaveBeenCalledOnce()
    immersive.value = false

    const name = document.createElement('input')
    document.body.append(name)
    name.focus()
    expect(escape()).toBe(true)
    expect(document.activeElement).not.toBe(name)
    expect(escape()).toBe(false)
  })

  it('stays open under a toast, not under a click on the page around it', async () => {
    const wrapper = await open()
    const { onInteractOutside } = wrapper.getComponent(uiStubs.UModal as never).props('content') as { onInteractOutside: (event: CustomEvent) => void }
    const outside = (slot: string) => {
      const target = document.createElement('div')
      target.dataset.slot = slot
      const event = new CustomEvent('interact', { cancelable: true, detail: { originalEvent: { target } } })
      onInteractOutside(event)
      return event.defaultPrevented
    }
    expect(outside('toast')).toBe(true)
    expect(outside('overlay')).toBe(false)
  })

  it('closes once the full game is deleted', async () => {
    const wrapper = await open()
    await wrapper.findAll('button').find(entry => entry.text() === 'Delete full game')!.trigger('click')
    await wrapper.get('.confirm-button').trigger('click')
    await flushPromises()
    expect(wrapper.find('[role="dialog"]').exists()).toBe(false)
  })
})

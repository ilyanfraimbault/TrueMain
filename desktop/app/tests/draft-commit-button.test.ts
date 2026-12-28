import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, inject, provide, ref } from 'vue'
import DraftCommitButton from '../app/components/draft/DraftCommitButton.vue'
import type { ChampSelectKind } from '~/composables/useChampSelectActions'
import { provideChampSelectActions } from '~/composables/useChampSelectActions'
import type { DraftState } from '~/types/lcu'
import { flush, stubReactivity } from './nuxt-stubs'

const ipc = vi.hoisted(() => ({ invoke: vi.fn() }))
vi.mock('@tauri-apps/api/core', () => ({ invoke: ipc.invoke }))

/**
 * Select, then commit, in both phases: a click on a champion hovers it in
 * silence, and one button under the champions — "Lock in" or "Ban" — completes
 * what the client shows hovered.
 */

const global = {
  stubs: {
    UTooltip: { props: ['text'], template: '<div :data-tooltip="text"><slot /></div>' },
    UPopover: {
      props: ['open'],
      emits: ['update:open'],
      template: '<div @click="$emit(\'update:open\', true)"><slot /><div v-if="open" data-popover><slot name="content" /></div></div>',
    },
    UButton: {
      props: ['label', 'disabled', 'ariaLabel'],
      emits: ['click'],
      template: '<button :disabled="disabled" :aria-label="ariaLabel" @click="$emit(\'click\')">{{ label }}</button>',
    },
  },
}

function actions(options: { kind?: ChampSelectKind | null, hovered?: number | null, canCommit?: boolean, ally?: boolean } = {}) {
  const commit = vi.fn()
  vi.stubGlobal('useChampSelectActions', () => ({
    writable: ref(true),
    kind: ref(options.kind === undefined ? 'pick' : options.kind),
    hovered: ref(options.hovered === undefined ? 105 : options.hovered),
    canCommit: ref(options.canCommit ?? true),
    pending: ref(null),
    allyHovering: () => (options.ally ? { position: 'JUNGLE' } : null),
    allyName: () => 'your Jungle',
    commit,
  }))
  return { commit }
}

beforeEach(() => {
  stubReactivity()
  vi.stubGlobal('provide', provide)
  vi.stubGlobal('inject', inject)
  vi.stubGlobal('useChampionStatics', () => ({ nameOf: () => 'Fizz' }))
})

afterEach(() => vi.unstubAllGlobals())

describe('DraftCommitButton', () => {
  it('locks in the selected pick on one click', async () => {
    const { commit } = actions()
    const wrapper = mount(DraftCommitButton, { props: { mode: 'pick' }, global })
    expect(wrapper.text()).toBe('Lock in')
    expect(wrapper.find('button').attributes('aria-label')).toBe('Lock in Fizz')
    await wrapper.find('button').trigger('click')
    expect(commit).toHaveBeenCalled()
  })

  it('bans the selected ban on one click, with no further question', async () => {
    const { commit } = actions({ kind: 'ban', ally: true })
    const wrapper = mount(DraftCommitButton, { props: { mode: 'ban' }, global })
    expect(wrapper.text()).toBe('Ban')
    expect(wrapper.find('button').attributes('aria-label')).toBe('Ban Fizz')
    expect(wrapper.find('[data-tooltip]').attributes('data-tooltip')).toBe('Ban Fizz: a ban cannot be undone')
    await wrapper.find('button').trigger('click')
    expect(commit).toHaveBeenCalled()
    expect(wrapper.find('[data-popover]').exists()).toBe(false)
  })

  it('asks first when the selected pick is an ally\'s pick intent', async () => {
    const { commit } = actions({ ally: true })
    const wrapper = mount(DraftCommitButton, { props: { mode: 'pick' }, global })
    await wrapper.find('button').trigger('click')
    expect(commit).not.toHaveBeenCalled()
    expect(wrapper.find('[data-popover]').text()).toContain('your Jungle\'s pick intent')
  })

  it('is disabled with nothing selected, and until our pick turn opens', () => {
    actions({ kind: 'ban', hovered: null, canCommit: false })
    const none = mount(DraftCommitButton, { props: { mode: 'ban' }, global })
    expect(none.find('button').attributes('disabled')).toBeDefined()
    expect(none.find('[data-tooltip]').attributes('data-tooltip')).toBe('Click a champion to select your ban')
    actions({ canCommit: false })
    const planning = mount(DraftCommitButton, { props: { mode: 'pick' }, global })
    expect(planning.find('button').attributes('disabled')).toBeDefined()
    expect(planning.find('[data-tooltip]').attributes('data-tooltip')).toBe('Your pick turn has not started')
  })

  it('shows nothing when the list is not what a click writes', () => {
    actions({ kind: 'pick' })
    expect(mount(DraftCommitButton, { props: { mode: 'ban' }, global }).find('button').exists()).toBe(false)
    actions({ kind: null })
    expect(mount(DraftCommitButton, { props: { mode: 'pick' }, global }).find('button').exists()).toBe(false)
  })
})

describe('provideChampSelectActions', () => {
  function draft(): DraftState {
    return {
      myPosition: 'MIDDLE',
      myChampion: 105,
      myChampionLocked: false,
      allyChampions: [],
      enemyChampions: [],
      myTeam: [{ championId: 105, position: 'MIDDLE', locked: false, isMe: true }],
      allyBans: [],
      enemyBans: [],
      secondsLeft: 30,
      timerPhase: 'BAN_PICK',
      myAction: { id: 1, kind: 'pick', championId: 105, inProgress: true, completed: false },
      myNextAction: null,
      turnsUntilMyAction: null,
      click: 'pick',
      hoveredPick: 105,
      canLock: true,
    }
  }

  function setup() {
    const toasts: { title: string }[] = []
    vi.stubGlobal('useToast', () => ({ add: (toast: { title: string }) => toasts.push(toast) }))
    vi.stubGlobal('insideTauri', () => false)
    let api!: ReturnType<typeof provideChampSelectActions>
    mount(defineComponent({ setup: () => { api = provideChampSelectActions(ref(draft())); return () => h('div') } }))
    return { api, toasts }
  }

  it('hovers without a toast', async () => {
    const { api, toasts } = setup()
    await api.hover(238)
    expect(toasts).toEqual([])
  })

  it('locks in through the shell, reads its choices, and says its refusal', async () => {
    ipc.invoke.mockReset()
    ipc.invoke.mockImplementation(async (name: string) => {
      if (name === 'champ_select_choices') return { writable: true, pickable: [105] }
      throw 'hover-mismatch'
    })
    const toasts: { title: string }[] = []
    vi.stubGlobal('useToast', () => ({ add: (toast: { title: string }) => toasts.push(toast) }))
    vi.stubGlobal('insideTauri', () => true)
    let api!: ReturnType<typeof provideChampSelectActions>
    mount(defineComponent({ setup: () => { api = provideChampSelectActions(ref(draft())); return () => h('div') } }))
    await api.commit()
    await flush()
    expect(ipc.invoke).toHaveBeenCalledWith('champ_select_lock', { kind: 'pick', championId: 105 })
    expect(ipc.invoke).toHaveBeenCalledWith('champ_select_choices')
    expect(toasts.map(toast => toast.title)).toEqual(['Your selection changed'])
  })

  it('bans the champion the client shows hovered on our ban, completing it — never hovering it again', async () => {
    ipc.invoke.mockReset()
    ipc.invoke.mockImplementation(async (name: string) => {
      if (name === 'champ_select_choices') return { writable: true, pickable: null }
    })
    vi.stubGlobal('useToast', () => ({ add: () => {} }))
    vi.stubGlobal('insideTauri', () => true)
    const banning: DraftState = { ...draft(), myAction: { id: 2, kind: 'ban', championId: 238, inProgress: true, completed: false }, click: 'ban', hoveredPick: null, canLock: false }
    let api!: ReturnType<typeof provideChampSelectActions>
    mount(defineComponent({ setup: () => { api = provideChampSelectActions(ref(banning)); return () => h('div') } }))
    await flush()
    expect(api.hovered.value).toBe(238)
    expect(api.canCommit.value).toBe(true)
    expect(api.availability(238)).toEqual({ allowed: false, reason: 'Hovered in the client' })
    await api.commit()
    expect(ipc.invoke).toHaveBeenCalledWith('champ_select_lock', { kind: 'ban', championId: 238 })
    expect(ipc.invoke).not.toHaveBeenCalledWith('champ_select_hover', expect.anything())
  })

  it('selects a ban with a hover, and commits nothing while no ban is hovered', async () => {
    ipc.invoke.mockReset()
    ipc.invoke.mockImplementation(async (name: string) => {
      if (name === 'champ_select_choices') return { writable: true, pickable: null }
    })
    vi.stubGlobal('useToast', () => ({ add: () => {} }))
    vi.stubGlobal('insideTauri', () => true)
    const banning: DraftState = { ...draft(), myAction: { id: 2, kind: 'ban', championId: 0, inProgress: true, completed: false }, click: 'ban', hoveredPick: null, canLock: false }
    let api!: ReturnType<typeof provideChampSelectActions>
    mount(defineComponent({ setup: () => { api = provideChampSelectActions(ref(banning)); return () => h('div') } }))
    await flush()
    expect(api.hovered.value).toBeNull()
    expect(api.canCommit.value).toBe(false)
    await api.commit()
    expect(ipc.invoke).not.toHaveBeenCalledWith('champ_select_lock', expect.anything())
    await api.hover(238)
    expect(ipc.invoke).toHaveBeenCalledWith('champ_select_hover', { kind: 'ban', championId: 238 })
  })

  it('says an unknown failure as nothing sent, in the shell\'s words', async () => {
    ipc.invoke.mockReset()
    ipc.invoke.mockRejectedValue('the client went away')
    const { api, toasts } = setup()
    await api.commit()
    expect(toasts).toEqual([expect.objectContaining({ title: 'Nothing was sent to the client', description: 'the client went away' })])
  })

  it('names the ally whose pick intent the client will not let us ban', async () => {
    ipc.invoke.mockReset()
    ipc.invoke.mockImplementation(async (name: string) => {
      if (name === 'champ_select_choices') return { writable: true, pickable: null }
      throw new Error(`unexpected ${name}`)
    })
    vi.stubGlobal('useToast', () => ({ add: () => {} }))
    vi.stubGlobal('insideTauri', () => true)
    const banning: DraftState = {
      ...draft(),
      myTeam: [
        { championId: null, position: 'MIDDLE', locked: false, isMe: true },
        { championId: 55, position: 'JUNGLE', locked: false, isMe: false },
      ],
      myAction: { id: 2, kind: 'ban', championId: 0, inProgress: true, completed: false },
      click: 'ban',
      hoveredPick: null,
      canLock: false,
    }
    let api!: ReturnType<typeof provideChampSelectActions>
    mount(defineComponent({ setup: () => { api = provideChampSelectActions(ref(banning)); return () => h('div') } }))
    await flush()
    expect(api.availability(55)).toEqual({ allowed: false, reason: 'Your Jungle\'s pick' })
    expect(api.availability(103)).toEqual({ allowed: true, reason: null })
    expect(api.availability(238).allowed).toBe(true)
  })
})

describe('DraftSuggestions — the same in both phases', () => {
  const champions = new Map([[103, { id: 103, name: 'Ahri' }], [238, { id: 238, name: 'Zed' }], [61, { id: 61, name: 'Orianna' }]])

  async function strip(hovered: number | null, kind: ChampSelectKind | null = 'pick', search = '') {
    const click = vi.fn()
    vi.stubGlobal('useChampionStatics', () => ({ nameOf: (id: number) => champions.get(id)?.name ?? '', loadingOf: () => null, champions: ref(champions) }))
    vi.stubGlobal('useChampSelectActions', () => ({ writable: ref(true), kind: ref(kind), hovered: ref(hovered) }))
    vi.stubGlobal('useDraftCardClick', () => ({
      selects: (id: number) => id !== 61,
      status: (id: number) => (id === 61 ? { text: 'Your Jungle\'s pick', tone: 'muted' } : null),
      click,
    }))
    vi.stubGlobal('useTierList', () => ({ entryOf: () => null, status: ref('ready') }))
    vi.stubGlobal('useDamageProfiles', () => ({ profileOf: () => null }))
    vi.stubGlobal('usePlayerRecord', () => ({ games: ref([]) }))
    const { default: DraftSuggestions } = await import('../app/components/draft/DraftSuggestions.vue')
    const wrapper = mount(DraftSuggestions, {
      props: {
        mode: kind === 'ban' ? 'ban' : 'pick',
        suggestions: [{ championId: 103, reasons: [], thin: false }, { championId: 238, reasons: [], thin: false }],
        hasPool: true,
        pending: false,
        position: 'MIDDLE',
        error: null,
        allies: [],
      },
      global: {
        stubs: {
          DraftSuggestionCard: {
            props: ['champion', 'focused', 'lead', 'status'],
            template: '<div data-card :data-id="champion.name" :data-focused="focused">{{ lead?.short }} {{ status?.text }}<slot /></div>',
          },
          DraftCommitButton: { props: ['mode'], template: '<span data-commit :data-mode="mode" />' },
          UTooltip: { template: '<div><slot /></div>' },
          UButton: true,
          UIcon: true,
          USwitch: true,
          UInput: { props: ['modelValue'], emits: ['update:modelValue'], mounted() { if (search) this.$emit('update:modelValue', search) }, template: '<input />' },
        },
      },
    })
    await wrapper.vm.$nextTick()
    return { wrapper, click }
  }

  for (const kind of ['pick', 'ban'] as const) {
    it(`on our ${kind}, rings the selected card, and puts one commit button under the cards, none on them`, async () => {
      const { wrapper, click } = await strip(238, kind)
      const cards = wrapper.findAll('[data-card]')
      // The best card stays in focus too: the selection rings its card without taking the focus off the best.
      expect(cards[1]!.attributes('data-focused')).toBe('true')
      expect(wrapper.findAll('[data-card] [data-commit]')).toHaveLength(0)
      expect(wrapper.findAll('[data-commit]').map(button => button.attributes('data-mode'))).toEqual([kind])
      await cards[0]!.find('button').trigger('click')
      expect(click).toHaveBeenCalledWith(103)
      expect(cards[0]!.find('button').attributes('aria-label')).toBe('Select Ahri')
    })
  }

  it('gives a selection the endpoint did not rank the same card, ringed, after the ranked ones', async () => {
    const { wrapper, click } = await strip(61, 'ban')
    const cards = wrapper.findAll('[data-card]')
    expect(cards.map(card => card.attributes('data-id'))).toEqual(['Ahri', 'Zed', 'Orianna'])
    expect(cards[2]!.attributes('data-focused')).toBe('true')
    expect(cards.map(card => card.text().includes('Not ranked'))).toEqual([false, false, true])
    await cards[2]!.find('button').trigger('click')
    expect(click).toHaveBeenCalledWith(61)
  })

  it('never calls a ranked selection the search filters out unranked', async () => {
    const { wrapper } = await strip(238, 'ban', 'ahri')
    const cards = wrapper.findAll('[data-card]')
    expect(cards.map(card => card.attributes('data-id'))).toEqual(['Ahri', 'Zed'])
    expect(wrapper.text()).not.toContain('Not ranked')
  })

  it('shows no commit button out of turn', async () => {
    const { wrapper } = await strip(null, null)
    expect(wrapper.findAll('[data-commit]')).toHaveLength(0)
  })

  it('writes on a searched champion\'s card why it cannot be selected', async () => {
    const { wrapper } = await strip(null, 'ban', 'o')
    const cards = wrapper.findAll('[data-card]')
    expect(cards.map(card => card.attributes('data-id'))).toEqual(['Orianna'])
    expect(cards[0]!.text()).toContain('Your Jungle\'s pick')
  })
})

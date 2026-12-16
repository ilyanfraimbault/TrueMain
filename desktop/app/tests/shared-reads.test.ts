import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { computed, effectScope, onScopeDispose, ref, shallowRef, watch, type Ref } from 'vue'
import ClientImportButton from '../app/components/ClientImportButton.vue'

/**
 * The building blocks the app's reads and writes share: `useKeyedRead` and the
 * reads built on it, `useShellValue` / `oncePerWindow`, `useDraftBuild`'s
 * cancellation, and `useClientAction` with its button — against stand-ins for
 * Nuxt's auto-imports.
 */

const api = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }))
vi.mock('~/composables/useApi', () => ({ apiGet: api.get, apiPost: api.post }))

let states: Map<string, Ref<unknown>>
let toasts: { title: string, description?: string, color?: string }[]
let mounted: (() => unknown)[]

const flush = () => new Promise(resolve => setTimeout(resolve, 0))

beforeEach(() => {
  vi.resetModules()
  states = new Map()
  toasts = []
  mounted = []
  api.get.mockReset()
  api.post.mockReset()
  vi.stubGlobal('useState', (key: string, init: () => unknown) => {
    if (!states.has(key)) states.set(key, ref(init()))
    return states.get(key)
  })
  vi.stubGlobal('onMounted', (run: () => unknown) => void mounted.push(run))
  vi.stubGlobal('ref', ref)
  vi.stubGlobal('shallowRef', shallowRef)
  vi.stubGlobal('computed', computed)
  vi.stubGlobal('watch', watch)
  vi.stubGlobal('onScopeDispose', () => {})
  vi.stubGlobal('apiGet', api.get)
  vi.stubGlobal('apiPost', api.post)
  vi.stubGlobal('useToast', () => ({ add: (toast: { title: string, description?: string, color?: string }) => toasts.push(toast) }))
})

afterEach(() => {
  vi.useRealTimers()
})

describe('useKeyedRead', () => {
  it('asks a key once, shares the answer between callers, and asks again only after a failure', async () => {
    const { useKeyedRead } = await import('~/composables/useKeyedRead')
    const first = useKeyedRead<number>('scores')
    const second = useKeyedRead<number>('scores')
    const read = vi.fn().mockRejectedValueOnce(new Error('offline')).mockResolvedValue(7)

    await first.load('a', read)
    expect(first.errorOf('a')).toBe('Error: offline')
    expect(first.answerOf('a')).toBeUndefined()

    const retry = second.load('a', read)
    expect(first.isPending('a')).toBe(true)
    expect(first.errorOf('a')).toBeNull()
    await first.load('a', read)
    await retry
    await second.load('a', read)

    expect(first.isPending('a')).toBe(false)
    expect(first.answerOf('a')).toBe(7)
    expect(read).toHaveBeenCalledTimes(2)
  })
})

describe('useShellValue', () => {
  it('follows the shell once per window, from the first caller\'s mount', async () => {
    let push: (event: { payload: string }) => void = () => {}
    const event = { listen: vi.fn(async (handler: typeof push) => ((push = handler), () => {})) }
    const read = vi.fn(async () => 'current')
    const { useShellValue } = await import('~/composables/useShellValue')

    const first = useShellValue('phase', event, read, () => 'none')
    const second = useShellValue('phase', event, read, () => 'none')
    expect(first.value.value).toBe('none')
    expect(mounted).toHaveLength(1)

    await mounted[0]!()
    await flush()
    expect(second.value.value).toBe('current')
    expect(second.ready.value).toBe(true)
    push({ payload: 'pushed' })
    expect(first.value.value).toBe('pushed')
    expect(event.listen).toHaveBeenCalledTimes(1)
    expect(read).toHaveBeenCalledTimes(1)
  })
})

describe('reads kept for the session', () => {
  const request = { position: 'MIDDLE', allies: [], enemies: [] } as never
  const answer = (games: number, matchup = { matchupRequested: false, matchupFound: false }) => ({
    ...matchup,
    lane: null,
    build: { corePath: [3157], firstItemId: 6655, buildTree: [], gamesConsidered: games, wins: 3 },
  })

  it('reads a main\'s draft build, null when they have no game of it, and keeps a failure apart', async () => {
    api.post.mockResolvedValueOnce(answer(5))
      .mockResolvedValueOnce(answer(0))
      .mockRejectedValueOnce(new Error('offline'))
    const { useTruemainDraftBuild } = await import('~/composables/useTruemainDraftBuild')
    const reads = useTruemainDraftBuild()

    await reads.load('Faker-KR1', 7, request)
    await reads.load('Other-EUW', 7, request)
    await reads.load('Gone-EUW', 7, request)

    expect(api.post).toHaveBeenCalledWith('/champions/7/composition-build', { ...request, player: 'Faker-KR1' })
    expect(reads.answerOf('Faker-KR1', 7, request)).toMatchObject({ championId: 7, games: 5, core: { itemPath: [3157] }, source: 'draft' })
    expect(reads.answerOf('Other-EUW', 7, request)).toBeNull()
    expect(reads.hasFailed('Gone-EUW', 7, request)).toBe(true)
    expect(reads.hasFailed('Faker-KR1', 7, request)).toBe(false)
  })

  it('reads the form benchmark of the player\'s role once, and sets it against their tier', async () => {
    api.get.mockResolvedValue({ position: 'MIDDLE', tiers: [{ tier: 'GOLD', samples: 40, kda: { median: 2.5 } }] })
    const { useFormBenchmark } = await import('~/composables/useFormBenchmark')
    const position = ref<string | null>(null)
    const tier = ref<string | null>('gold')

    const { reference } = useFormBenchmark(position, tier)
    expect(reference.value).toBeNull()
    position.value = 'MIDDLE'
    await vi.waitFor(() => expect(reference.value).toEqual({ tier: 'GOLD', position: 'MIDDLE', samples: 40, medians: { kda: 2.5 } }))
    useFormBenchmark(position, tier)
    await flush()

    expect(api.get).toHaveBeenCalledTimes(1)
    expect(api.get).toHaveBeenCalledWith('/benchmarks/form', { position: 'MIDDLE' }, { background: true })
  })
})

describe('useDraftBuild', () => {
  const request = { position: 'MIDDLE', allies: [], enemies: [] } as never
  const composition = (matchup: { matchupRequested: boolean, matchupFound: boolean }) => ({
    ...matchup,
    lane: { games: 12 },
    build: { corePath: [3157], firstItemId: 6655, buildTree: [], gamesConsidered: 9, wins: 5 },
  })

  async function draftBuild(subject: Ref<unknown>) {
    const { useDraftBuild } = await import('~/composables/useDraftBuild')
    const scope = effectScope()
    const result = scope.run(() => useDraftBuild(subject as never))!
    return { ...result, scope }
  }

  it('reads the draft\'s build after the picks settle, and drops it when the draft goes', async () => {
    vi.useFakeTimers()
    api.post.mockResolvedValue(composition({ matchupRequested: true, matchupFound: true }))
    const subject = ref<unknown>({ championId: 103, request })
    const { build, pending } = await draftBuild(subject)

    expect(pending.value).toBe(true)
    await vi.advanceTimersByTimeAsync(150)
    expect(build.value).toMatchObject({ championId: 103, games: 9, lane: { games: 12 }, source: 'draft' })
    expect(pending.value).toBe(false)

    subject.value = null
    await vi.advanceTimersByTimeAsync(0)
    expect(build.value).toBeNull()
  })

  it('falls back to the lane build when the matchup was never recorded', async () => {
    vi.useFakeTimers()
    api.post.mockResolvedValue(composition({ matchupRequested: true, matchupFound: false }))
    api.get.mockResolvedValue({ builds: [{ core: { itemPath: [1] }, firstItemId: 2, buildTree: [], games: 10, winRate: 0.55 }] })
    const { build } = await draftBuild(ref({ championId: 103, request }))

    await vi.advanceTimersByTimeAsync(150)
    expect(api.get).toHaveBeenCalledWith('/champions/103', { position: 'MIDDLE' }, { background: true, signal: expect.any(AbortSignal) })
    expect(build.value).toMatchObject({ games: 10, wins: 6, lane: null, source: 'standard' })
  })

  it('says why a read failed, and stays silent when a newer read superseded it', async () => {
    vi.useFakeTimers()
    api.post.mockRejectedValueOnce(new Error('offline'))
    const subject = ref<unknown>({ championId: 103, request })
    const { error } = await draftBuild(subject)

    await vi.advanceTimersByTimeAsync(150)
    expect(error.value).toBe('Error: offline')

    api.post.mockRejectedValueOnce({ kind: 'superseded', message: 'superseded' })
    subject.value = { championId: 7, request }
    await vi.advanceTimersByTimeAsync(150)
    expect(error.value).toBeNull()
  })

  it('drops an answer to a draft that changed while it was out', async () => {
    vi.useFakeTimers()
    let answer: (value: unknown) => void = () => {}
    api.post.mockImplementationOnce(() => new Promise(resolve => (answer = resolve)))
      .mockResolvedValue(composition({ matchupRequested: false, matchupFound: false }))
    const subject = ref<unknown>({ championId: 103, request })
    const { build } = await draftBuild(subject)

    await vi.advanceTimersByTimeAsync(150)
    subject.value = { championId: 7, request }
    answer(composition({ matchupRequested: false, matchupFound: false }))
    await vi.advanceTimersByTimeAsync(0)
    expect(build.value).toBeNull()
    await vi.advanceTimersByTimeAsync(150)
    expect(build.value?.championId).toBe(7)
  })
  it('drops the read still out when its scope goes', async () => {
    vi.useFakeTimers()
    vi.stubGlobal('onScopeDispose', onScopeDispose)
    let answer: (value: unknown) => void = () => {}
    api.post.mockImplementationOnce(() => new Promise(resolve => (answer = resolve)))
    const { build, scope } = await draftBuild(ref({ championId: 103, request }))

    await vi.advanceTimersByTimeAsync(150)
    scope.stop()
    answer(composition({ matchupRequested: false, matchupFound: false }))
    await vi.advanceTimersByTimeAsync(0)
    expect(build.value).toBeNull()
  })
})

describe('useNarrowWindow', () => {
  it('starts wide outside a window to measure', async () => {
    const { useNarrowWindow } = await import('~/composables/useNarrowWindow')
    expect(useNarrowWindow().value).toBe(false)
  })
})

describe('useClientAction', () => {
  it('says what it did, a known refusal as a warning or a failure, and anything else in the shell\'s words', async () => {
    vi.useFakeTimers()
    const { useClientAction } = await import('~/composables/useClientAction')
    const write = vi.fn()
      .mockResolvedValueOnce({ title: 'Runes imported', description: 'Ahri' })
      .mockRejectedValueOnce('not-in-champ-select')
      .mockRejectedValueOnce(new Error('read-failed'))
      .mockRejectedValueOnce('boom')
    const action = useClientAction(write, {
      failure: 'Could not import',
      refusals: {
        'not-in-champ-select': { title: 'Not in champ select' },
        'read-failed': { title: 'Could not read the build', failed: true },
      },
    })

    await action.run()
    expect(action.done.value).toBe(true)
    await vi.advanceTimersByTimeAsync(2_500)
    expect(action.done.value).toBe(false)
    await action.run()
    await action.run()
    await action.run()

    expect(toasts.map(toast => [toast.title, toast.color])).toEqual([
      ['Runes imported', 'success'],
      ['Not in champ select', 'warning'],
      ['Could not read the build', 'error'],
      ['Could not import', 'error'],
    ])
    expect(toasts[3]?.description).toBe('boom')
  })

  it('runs one write at a time', async () => {
    const { useClientAction } = await import('~/composables/useClientAction')
    let finish: (value: unknown) => void = () => {}
    const write = vi.fn(() => new Promise<{ title: string }>(resolve => (finish = resolve as never)))
    const action = useClientAction(write, { failure: 'Could not import' })

    const first = action.run()
    expect(action.pending.value).toBe(true)
    await action.run()
    finish({ title: 'Done' })
    await first

    expect(write).toHaveBeenCalledTimes(1)
    expect(action.pending.value).toBe(false)
  })
})

describe('ClientImportButton', () => {
  const global = {
    stubs: {
      UTooltip: { props: ['text'], template: '<div :data-tooltip="text"><slot /></div>' },
      UButton: {
        props: ['icon', 'loading', 'ariaLabel'],
        emits: ['click'],
        template: '<button :data-icon="icon" :data-loading="loading" :aria-label="ariaLabel" @click="$emit(\'click\')" />',
      },
    },
  }

  it('labels the write in its tooltip, shows it went through, and reports the click', async () => {
    const wrapper = mount(ClientImportButton, { props: { label: 'Import runes', pending: false }, global })
    const button = wrapper.get('button')
    expect(wrapper.get('[data-tooltip]').attributes('data-tooltip')).toBe('Import runes')
    expect(button.attributes('data-icon')).toBe('i-lucide-download')
    expect(button.attributes('aria-label')).toBe('Import runes')

    await button.trigger('click')
    expect(wrapper.emitted('click')).toHaveLength(1)

    await wrapper.setProps({ done: true, pending: true })
    expect(wrapper.get('[data-tooltip]').attributes('data-tooltip')).toBe('Imported')
    expect(button.attributes('data-icon')).toBe('i-lucide-check')
    expect(button.attributes('data-loading')).toBe('true')
  })
})

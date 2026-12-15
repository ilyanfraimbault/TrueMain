import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { createError, getQuery } from 'h3'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import { useOps } from '~/composables/useOps'

// `useOps` on Nuxt's own data cache: a panel returning to a read draws the payload
// Nuxt kept at once and revalidates behind it, a failed revalidation keeps it, and the
// end of the session empties it.

const { server, windowed } = vi.hoisted(() => ({
  server: { calls: 0, answers: [] as ((value: unknown) => void)[], fail: false },
  // The filtered read's requests in flight, by the window each one asked for.
  windowed: [] as { windowDays: number, resolve: (value: unknown) => void }[],
}))
registerEndpoint('/api/ops/stats/overview', () => {
  server.calls++
  if (server.fail) {
    throw createError({ status: 503 })
  }
  return new Promise(resolve => server.answers.push(resolve))
})
registerEndpoint('/api/ops/desktop/usage', (event) => {
  const windowDays = Number(getQuery(event).windowDays)
  return new Promise(resolve => windowed.push({ windowDays, resolve }))
})

const Panel = defineComponent({
  setup() {
    // Not the whole result: `useFetch`'s is thenable, which would make this an async setup.
    const { data, pending, refreshing, error, refresh } = useOps('/stats/overview')
    return { data, pending, refreshing, error, refresh }
  },
  render: () => h('div'),
})

interface PanelVm {
  data: { totalMatches: number } | undefined
  pending: boolean
  refreshing: boolean
  error: unknown
  refresh: () => Promise<void>
}

async function mountPanel() {
  const wrapper = await mountSuspended(Panel)
  return { wrapper, vm: wrapper.vm as unknown as PanelVm }
}

/** Answer the oldest request in flight, and wait for the panel to draw it. */
async function answer(vm: PanelVm, totalMatches: number) {
  await vi.waitFor(() => expect(server.answers.length).toBeGreaterThan(0))
  server.answers.shift()!({ totalMatches })
  await vi.waitFor(() => expect(vm.data).toEqual({ totalMatches }))
  await vi.waitFor(() => expect(vm.refreshing).toBe(false))
}

beforeEach(() => {
  windowed.length = 0
  server.calls = 0
  server.answers = []
  server.fail = false
})

describe('useOps on Nuxt\'s data cache', () => {
  it('draws the kept payload on a return and revalidates behind it', async () => {
    const first = await mountPanel()
    expect(first.vm.pending).toBe(true)
    await answer(first.vm, 1)
    first.wrapper.unmount()

    const back = await mountPanel()
    expect(back.vm.data).toEqual({ totalMatches: 1 })
    expect(back.vm.pending).toBe(false)
    expect(back.vm.refreshing).toBe(true)
    await answer(back.vm, 2)
    expect(server.calls).toBe(2)
  })

  it('keeps the payload on screen when a refresh fails', async () => {
    const { vm } = await mountPanel()
    await answer(vm, 5)
    server.fail = true
    await vm.refresh()
    await vi.waitFor(() => expect(vm.error).toBeTruthy())
    expect(vm.data).toEqual({ totalMatches: 5 })
    expect(vm.pending).toBe(false)
  })

  it('sends a refresh to the network over the drawn payload', async () => {
    const { vm } = await mountPanel()
    await answer(vm, 1)
    void vm.refresh()
    await vi.waitFor(() => expect(vm.refreshing).toBe(true))
    expect(vm.pending).toBe(false)
    expect(vm.data).toEqual({ totalMatches: 1 })
    await answer(vm, 3)
    expect(server.calls).toBe(2)
  })

  it('draws nothing from a session that ended', async () => {
    const first = await mountPanel()
    await answer(first.vm, 7)
    first.wrapper.unmount()
    const session = useState<{ user: { username: string } } | null>('nuxt-session')
    session.value = null
    await nextTick()
    session.value = { user: { username: 'operator' } }

    const next = await mountPanel()
    expect(next.vm.data).toBeUndefined()
    expect(next.vm.pending).toBe(true)
    await answer(next.vm, 8)
  })
})

// A panel behind a filter: every figure it ever draws is recorded, so a frame showing
// the other window's figure — however brief — fails the test.
const windowDays = ref(7)
const drawn: string[] = []
const FilteredPanel = defineComponent({
  setup() {
    const { data, pending } = useOps('/desktop/usage', () => ({ windowDays: windowDays.value }))
    return () => {
      const figure = pending.value ? 'loading' : String((data.value as { sessions: number } | undefined)?.sessions)
      drawn.push(figure)
      return h('div', figure)
    }
  },
})

/** Answer the request in flight for `days` with a figure equal to the window. */
async function answerWindow(days: number) {
  await vi.waitFor(() => expect(windowed.some(request => request.windowDays === days)).toBe(true))
  const index = windowed.findIndex(request => request.windowDays === days)
  windowed.splice(index, 1)[0]!.resolve({ sessions: days })
  await vi.waitFor(() => expect(drawn.at(-1)).toBe(String(days)))
}

/**
 * Switch the filter once its request is out, and return what the panel shows then. The
 * screen is read too: a figure that did not change re-renders nothing, so `drawn` alone
 * would miss the old one staying up.
 */
async function switchTo(wrapper: { text: () => string }, days: number) {
  drawn.length = 0
  windowDays.value = days
  await vi.waitFor(() => expect(windowed.some(request => request.windowDays === days)).toBe(true))
  await nextTick()
  drawn.push(wrapper.text())
  return wrapper.text()
}

describe('useOps behind a filter', () => {
  beforeEach(() => {
    windowDays.value = 7
    drawn.length = 0
  })

  it('never draws the previous window\'s figures while the new one loads', async () => {
    const wrapper = await mountSuspended(FilteredPanel)
    await answerWindow(7)

    // A window never fetched: the loading state, not the 7-day figure.
    expect(await switchTo(wrapper, 30)).toBe('loading')
    await answerWindow(30)
    expect(drawn).not.toContain('7')

    // Back to a window fetched earlier, its answer delayed: its own kept figure at once.
    expect(await switchTo(wrapper, 7)).toBe('7')
    await answerWindow(7)
    expect(drawn).not.toContain('30')

    expect(await switchTo(wrapper, 30)).toBe('30')
    await answerWindow(30)
    expect(drawn).not.toContain('7')
  })
})

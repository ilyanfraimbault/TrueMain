import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { getQuery } from 'h3'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import KnownPlayersPage from '~/pages/known-players.vue'
import { emitModel } from './page-stubs'

// The Known players page in the running app: one tab per queue, read from `?status=`,
// each tab's count in its label, and the frame's refresh button reloading the open tab.

const { calls, held } = vi.hoisted(() => ({
  calls: { personas: 0, personaQueries: [] as Record<string, unknown>[], homonymQueries: [] as Record<string, unknown>[], conflicts: [] as Record<string, unknown>[], channel: 0, homonyms: 0 },
  // A route answers once its gate opens: what a tab draws while its page is on the way.
  held: { conflicts: null as Promise<void> | null, homonyms: null as Promise<void> | null },
}))
registerEndpoint('/api/ops/personas', (event) => {
  calls.personas++
  calls.personaQueries.push(getQuery(event))
  return { personas: [], total: 60, page: 1, pageSize: 25 }
})
registerEndpoint('/api/ops/personas/conflicts', async (event) => {
  calls.conflicts.push(getQuery(event))
  await held.conflicts
  return { conflicts: [], total: 60, page: 1, pageSize: 25, open: 4, resolved: 9 }
})
registerEndpoint('/api/ops/personas/channel-conflicts', () => {
  calls.channel++
  return { conflicts: [], total: 25, page: 1, pageSize: 10 }
})
registerEndpoint('/api/ops/personas/homonyms', async (event) => {
  calls.homonyms++
  calls.homonymQueries.push(getQuery(event))
  await held.homonyms
  return { groups: [], total: 17, page: 1, pageSize: 10 }
})

beforeEach(() => {
  calls.personas = 0
  calls.personaQueries = []
  calls.homonymQueries = []
  calls.conflicts = []
  calls.channel = 0
  calls.homonyms = 0
  held.conflicts = null
  held.homonyms = null
})

/** Holds `route`'s answers back until the returned function is called. */
function hold(route: keyof typeof held) {
  let open!: () => void
  held[route] = new Promise((resolve) => {
    open = resolve
  })
  return open
}

async function mountAt(route: string) {
  const wrapper = await mountSuspended(KnownPlayersPage, { route })
  await flushPromises()
  return wrapper
}

const tabLabels = (wrapper: Awaited<ReturnType<typeof mountAt>>) =>
  wrapper.findAll('[role="tab"]').map(tab => tab.text())

const refreshButton = (wrapper: Awaited<ReturnType<typeof mountAt>>) =>
  wrapper.find('button[aria-label="Refresh"]')

describe('the Known players page', () => {
  it('opens on the players, with uncounted tabs, and refreshes the directory', async () => {
    const wrapper = await mountAt('/known-players')
    await vi.waitFor(() => expect(wrapper.text()).toContain('60 players'))
    expect(tabLabels(wrapper)).toEqual(['Players', 'Open conflicts', 'Resolved conflicts', 'Homonyms'])

    const before = calls.personas
    await refreshButton(wrapper).trigger('click')
    await flushPromises()
    expect(calls.personas).toBeGreaterThan(before)
  })

  it('counts both conflict queues once the conflicts tab is open, and refreshes them', async () => {
    const wrapper = await mountAt('/known-players?status=open&conflict=c9&player=p1')
    await vi.waitFor(() => expect(tabLabels(wrapper)).toContain('Open conflicts · 29'))
    expect(tabLabels(wrapper)).toContain('Resolved conflicts · 9')
    expect(calls.conflicts.at(-1)).toMatchObject({ status: 'Open' })

    const before = calls.conflicts.length
    await refreshButton(wrapper).trigger('click')
    await flushPromises()
    expect(calls.conflicts.length).toBeGreaterThan(before)
  })

  it('reads the resolved queue from `?status=resolved`', async () => {
    const wrapper = await mountAt('/known-players?status=resolved')
    await vi.waitFor(() => expect(tabLabels(wrapper)).toContain('Resolved conflicts · 9'))
    expect(calls.conflicts.at(-1)).toMatchObject({ status: 'Resolved' })
  })

  it('counts the homonyms on their tab and refreshes them', async () => {
    const wrapper = await mountAt('/known-players?status=homonyms')
    await vi.waitFor(() => expect(tabLabels(wrapper)).toContain('Homonyms · 17'))
    expect(wrapper.text()).toContain('No homonym left')

    const before = calls.homonyms
    await refreshButton(wrapper).trigger('click')
    await flushPromises()
    expect(calls.homonyms).toBeGreaterThan(before)
  })

  it('counts no tab before its queue\'s page arrives', async () => {
    const openConflicts = hold('conflicts')
    const conflicts = await mountAt('/known-players?status=open')
    await vi.waitFor(() => expect(calls.channel).toBeGreaterThan(0))
    await flushPromises()
    expect(tabLabels(conflicts)).toEqual(['Players', 'Open conflicts', 'Resolved conflicts', 'Homonyms'])
    openConflicts()
    await vi.waitFor(() => expect(tabLabels(conflicts)).toContain('Open conflicts · 29'))

    const openHomonyms = hold('homonyms')
    const homonyms = await mountAt('/known-players?status=homonyms')
    await vi.waitFor(() => expect(calls.homonyms).toBeGreaterThan(0))
    await flushPromises()
    expect(tabLabels(homonyms)).toContain('Homonyms')
    openHomonyms()
    await vi.waitFor(() => expect(tabLabels(homonyms)).toContain('Homonyms · 17'))
  })

  it('moves between tabs through the route, keeping each tab\'s own deep link', async () => {
    const wrapper = await mountAt('/known-players?player=p1')
    const router = useRouter()
    const homonyms = wrapper.findAll('[role="tab"]').find(tab => tab.text().startsWith('Homonyms'))
    await homonyms!.trigger('mousedown', { button: 0 })
    await vi.waitFor(() => expect(router.currentRoute.value.query.status).toBe('homonyms'))
    expect(router.currentRoute.value.query.player).toBeUndefined()

    const vm = wrapper.vm as unknown as { status: string }
    vm.status = 'Resolved'
    await vi.waitFor(() => expect(router.currentRoute.value.query.status).toBe('resolved'))
    vm.status = 'Open'
    await vi.waitFor(() => expect(router.currentRoute.value.query.status).toBe('open'))
  })

  it('filters and pages each list from its own controls', async () => {
    const players = await mountAt('/known-players')
    await emitModel(players, 'UInput', 'caps', 'Search known players')
    await emitModel(players, 'USelect', 'Conflicts', 'Which known players')
    await emitModel(players, 'USelect', 'LoLPros', 'Source')
    await vi.waitFor(() => expect(calls.personaQueries.at(-1)).toMatchObject({ search: 'caps', view: 'Conflicts', source: 'LoLPros' }))
    await emitModel(players, 'ServerPagination', 2, 0, 'page')
    await vi.waitFor(() => expect(calls.personaQueries.at(-1)).toMatchObject({ page: '2' }))

    const conflicts = await mountAt('/known-players?status=open')
    await emitModel(conflicts, 'UInput', 'faker', 'Search conflicts')
    await emitModel(conflicts, 'USelect', 'LoLPros', 'Source')
    await vi.waitFor(() => expect(calls.conflicts.at(-1)).toMatchObject({ search: 'faker', source: 'LoLPros' }))
    await emitModel(conflicts, 'ServerPagination', 2, 0, 'page')
    await vi.waitFor(() => expect(calls.conflicts.at(-1)).toMatchObject({ page: '2' }))
    const channel = calls.channel
    await emitModel(conflicts, 'ServerPagination', 2, 1, 'page')
    await vi.waitFor(() => expect(calls.channel).toBeGreaterThan(channel))

    const homonyms = await mountAt('/known-players?status=homonyms')
    await emitModel(homonyms, 'UInput', 'zeus', 'Search homonyms')
    await vi.waitFor(() => expect(calls.homonymQueries.at(-1)).toMatchObject({ search: 'zeus' }))
    await vi.waitFor(() => expect(homonyms.text()).toContain('No homonym matches this search.'))
    await emitModel(homonyms, 'ServerPagination', 2, 0, 'page')
    await vi.waitFor(() => expect(calls.homonymQueries.at(-1)).toMatchObject({ page: '2' }))
  })
})

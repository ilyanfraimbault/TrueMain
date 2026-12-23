import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { getQuery } from 'h3'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import LogsPage from '~/pages/logs.vue'
import { ALL } from '~/utils/filters'

// The portal's paged lists share one `usePagedList`: one filter object, Clear back to its
// defaults, `ALL` and blanks left out of the query, any filter change back to page 1, and
// the "Since" bound sampled once per window. Pinned through the Logs page, the list that
// also keeps `?level=` in the URL.

const { endpoint } = vi.hoisted(() => ({ endpoint: { queries: [] as Record<string, unknown>[] } }))
registerEndpoint('/api/ops/logs', (event) => {
  endpoint.queries.push(getQuery(event))
  return { entries: [], total: 400, page: 1, pageSize: 50, eventTypes: ['RunFailed'], processes: ['Api'] }
})
const lastQuery = () => endpoint.queries.at(-1)

interface LogsVm {
  filters: Record<string, unknown>
  page: number
  hasActiveFilters: boolean
  resetFilters: () => void
}

async function mountLogs(route = '/logs') {
  const wrapper = await mountSuspended(LogsPage, { route })
  await vi.waitFor(() => expect(endpoint.queries.length).toBeGreaterThan(0))
  return { wrapper, vm: wrapper.vm as unknown as LogsVm }
}

beforeEach(() => {
  endpoint.queries = []
})

afterEach(() => {
  vi.useRealTimers()
})

describe('usePagedList, through the Logs page', () => {
  it('opens on Warning and above, at rest, with only the set filters in the query', async () => {
    const { wrapper, vm } = await mountLogs()
    expect(lastQuery()).toEqual({ level: 'Warning', page: '1', pageSize: '50' })
    expect(vm.hasActiveFilters).toBe(false)
    await vi.waitFor(() => expect(wrapper.text()).toContain('Page 1 of 8'))
  })

  it('reads ?level=, drops ALL, and goes back to page 1 when a filter changes', async () => {
    const { vm } = await mountLogs('/logs?level=all')
    expect(lastQuery()).toEqual({ page: '1', pageSize: '50' })
    expect(vm.hasActiveFilters).toBe(true)

    vm.page = 3
    await flushPromises()
    expect(lastQuery()).toMatchObject({ page: '3' })

    vm.filters.eventType = 'RunFailed'
    vm.filters.hasException = true
    vm.filters.category = '  Ingestor '
    await flushPromises()
    expect(lastQuery()).toEqual({ eventType: 'RunFailed', hasException: 'true', category: 'Ingestor', page: '1', pageSize: '50' })
    expect(vm.page).toBe(1)
  })

  it('asks only for page 1 when a filter changes away from another page', async () => {
    const { vm } = await mountLogs()
    vm.page = 2
    await vi.waitFor(() => expect(lastQuery()).toMatchObject({ page: '2' }))
    await flushPromises()

    endpoint.queries = []
    vm.filters.process = 'Api'
    await flushPromises()
    await vi.waitFor(() => expect(endpoint.queries.length).toBeGreaterThan(0))
    await flushPromises()
    expect(endpoint.queries).toEqual([{ level: 'Warning', process: 'Api', page: '1', pageSize: '50' }])
    expect(vm.page).toBe(1)

    // Back to the filters page 2 was chosen under: still page 1, not the page left there.
    vm.filters.process = ALL
    await flushPromises()
    expect(vm.page).toBe(1)
    await vi.waitFor(() => expect(lastQuery()).toEqual({ level: 'Warning', page: '1', pageSize: '50' }))
  })

  it('asks only for the settled search\'s page 1 when typing on another page', async () => {
    const { vm } = await mountLogs()
    vm.page = 2
    await vi.waitFor(() => expect(lastQuery()).toMatchObject({ page: '2' }))
    await flushPromises()

    endpoint.queries = []
    vm.filters.search = 'time'
    await flushPromises()
    vm.filters.search = 'timeout'
    await vi.waitFor(() => expect(lastQuery()).toMatchObject({ search: 'timeout' }))
    await flushPromises()
    expect(endpoint.queries).toEqual([{ level: 'Warning', search: 'timeout', page: '1', pageSize: '50' }])
  })

  it('clears back to the defaults, not to a filterless view', async () => {
    const { vm } = await mountLogs('/logs?level=Error')
    vm.filters.process = 'Api'
    await flushPromises()
    expect(lastQuery()).toMatchObject({ level: 'Error', process: 'Api' })

    vm.resetFilters()
    await vi.waitFor(() => expect(lastQuery()).toEqual({ level: 'Warning', page: '1', pageSize: '50' }))
    expect(vm.hasActiveFilters).toBe(false)
  })

  it('samples the window once, so paging does not slide it', async () => {
    const { vm } = await mountLogs()
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-10-26T00:00:00.000Z'))
    vm.filters.since = '1h'
    await flushPromises()
    expect(lastQuery()).toMatchObject({ since: '2026-10-25T23:00:00.000Z', page: '1' })

    vi.setSystemTime(new Date('2026-10-26T00:10:00.000Z'))
    vm.page = 2
    await flushPromises()
    expect(lastQuery()).toMatchObject({ since: '2026-10-25T23:00:00.000Z', page: '2' })
  })

  it('waits for the typing to settle before searching', async () => {
    const { vm } = await mountLogs()
    vm.filters.search = 'timeout'
    await flushPromises()
    expect(endpoint.queries.some(query => 'search' in query)).toBe(false)
    await vi.waitFor(() => expect(lastQuery()).toMatchObject({ search: 'timeout', page: '1' }))
  })
})

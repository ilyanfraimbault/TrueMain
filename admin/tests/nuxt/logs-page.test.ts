import type { CrashReportReadModel, LogEntryReadModel } from '#site-shared/contract/api'
import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { getQuery } from 'h3'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import LogsPage from '~/pages/logs.vue'
import { emitFrom, emitModel, pageStubs } from './page-stubs'

// The Logs page in the running app: the logs tab's toolbar filters and detail slide-over,
// and the Crashes tab (`?view=crashes`) with its own filters, selection and detail.

const log = (overrides: Partial<LogEntryReadModel> = {}): LogEntryReadModel => ({
  id: 'l1',
  timestampUtc: '2026-10-25T10:00:00Z',
  level: 'Error',
  category: 'TrueMain.Ingestor',
  message: 'Match fetch failed',
  exception: null,
  processName: 'Ingestor',
  host: 'ingestor-1',
  eventType: 'RunFailed',
  traceId: null,
  requestMethod: null,
  requestPath: null,
  statusCode: null,
  durationMs: null,
  ...overrides,
} as LogEntryReadModel)

const crash = (overrides: Partial<CrashReportReadModel> = {}): CrashReportReadModel => ({
  id: 'c1',
  timestampUtc: '2026-10-25T10:00:00Z',
  processName: 'Ingestor',
  source: 'UncleanShutdown',
  explanation: 'The process stopped without shutting down.',
  exceptionType: 'System.OutOfMemoryException',
  message: 'Out of memory',
  stackTrace: null,
  innerExceptions: [],
  host: 'ingestor-1',
  osDescription: null,
  uptimeSeconds: 3600,
  runtimeVersion: null,
  appVersion: null,
  workingSetBytes: 1024,
  totalManagedMemoryBytes: 2048,
  gen0Collections: 1,
  gen1Collections: 0,
  gen2Collections: 0,
  exitCode: null,
  recentLogTail: [],
  ...overrides,
} as CrashReportReadModel)

const { calls } = vi.hoisted(() => ({ calls: { logs: [] as Record<string, unknown>[], crashes: [] as Record<string, unknown>[] } }))
registerEndpoint('/api/ops/logs', (event) => {
  calls.logs.push(getQuery(event))
  return { entries: [log()], total: 400, page: 1, pageSize: 50, eventTypes: ['RunFailed'], processes: ['Ingestor'] }
})
registerEndpoint('/api/ops/crashes', (event) => {
  calls.crashes.push(getQuery(event))
  return {
    entries: [crash(), crash({ id: 'c2', source: 'SomethingNew', exceptionType: null, message: null })],
    total: 60,
    page: 1,
    pageSize: 25,
    sources: ['UncleanShutdown', 'SomethingNew'],
    processes: ['Ingestor'],
  }
})

beforeEach(() => {
  calls.logs = []
  calls.crashes = []
})

async function mountAt(route: string) {
  const wrapper = await mountSuspended(LogsPage, { route, global: { stubs: pageStubs } })
  await flushPromises()
  return wrapper
}

describe('the Logs page, logs tab', () => {
  it('sends every toolbar filter, says the level is a floor, and clears back to Warning', async () => {
    const wrapper = await mountAt('/logs')
    await emitModel(wrapper, 'USelect', 'Error', 'Level')
    await emitModel(wrapper, 'USelect', 'RunFailed', 'Event')
    await emitModel(wrapper, 'USelect', 'Ingestor', 'Process')
    await emitModel(wrapper, 'USelect', 'all', 'Since')
    await emitModel(wrapper, 'UInput', 'TrueMain', 'Category')
    await emitModel(wrapper, 'UInput', 'timeout', 'Search message')
    await emitModel(wrapper, 'USwitch', true)
    await vi.waitFor(() => expect(calls.logs.at(-1)).toMatchObject({
      level: 'Error',
      eventType: 'RunFailed',
      process: 'Ingestor',
      category: 'TrueMain',
      search: 'timeout',
      hasException: 'true',
    }))
    expect(wrapper.text()).toContain('Showing Error and above.')

    // The pager is gone while a new filter's page loads; it comes back with the answer.
    await vi.waitFor(() => emitModel(wrapper, 'UPagination', 3, 0, 'page'))
    await vi.waitFor(() => expect(calls.logs.at(-1)).toMatchObject({ page: '3' }))

    const clear = wrapper.findAll('button').find(button => button.text() === 'Clear')
    await clear!.trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('Showing Warning and above.')

    // The table's "show every level" link lifts the floor.
    await emitFrom(wrapper, 'LogsTable', 'onShowAllLevels', undefined)
    expect(wrapper.text()).not.toContain('and above.')
  })

  it('opens a row in the detail slide-over and closes it when the tab changes', async () => {
    const wrapper = await mountAt('/logs')
    const vm = wrapper.vm as unknown as { detailOpen: boolean, selectedEntry: LogEntryReadModel | null, openDetail: (entry: LogEntryReadModel) => void }
    vm.openDetail(log())
    await flushPromises()
    expect(vm.detailOpen).toBe(true)
    expect(vm.selectedEntry?.id).toBe('l1')

    await emitModel(wrapper, 'UTabs', 'crashes')
    await vi.waitFor(() => expect(useRouter().currentRoute.value.query.view).toBe('crashes'))
    expect(vm.detailOpen).toBe(false)
  })
})

describe('the Logs page, Crashes tab', () => {
  it('lists the crashes with their filters, and has no navbar refresh of its own', async () => {
    const wrapper = await mountAt('/logs?view=crashes')
    await vi.waitFor(() => expect(wrapper.text()).toContain('60 crashes'))
    expect(wrapper.text()).toContain('Unclean shutdown')
    expect(wrapper.text()).toContain('OutOfMemoryException')
    // The panel's own refresh, inside the body; the frame shows none for this tab.
    expect(wrapper.findAll('button[aria-label="Refresh"]')).toHaveLength(1)

    await emitModel(wrapper, 'USelect', 'Ingestor', 'Process')
    await emitModel(wrapper, 'USelect', 'SomethingNew', 'Source')
    await emitModel(wrapper, 'USelect', '24h', 'Since')
    await emitModel(wrapper, 'UInput', 'memory', 'Search message or stack')
    await vi.waitFor(() => expect(calls.crashes.at(-1)).toMatchObject({ process: 'Ingestor', source: 'SomethingNew', search: 'memory', page: '1' }))
    expect(calls.crashes.at(-1)?.since).toBeTypeOf('string')

    // The pager is gone while a new filter's page loads; it comes back with the answer.
    await vi.waitFor(() => emitModel(wrapper, 'UPagination', 2, 0, 'page'))
    await vi.waitFor(() => expect(calls.crashes.at(-1)).toMatchObject({ page: '2' }))

    // Page 2 was never fetched: the panel loads, its refresh with it, until it lands.
    await vi.waitFor(() => expect(wrapper.find('button[aria-label="Refresh"]').attributes('disabled')).toBeUndefined())
    const before = calls.crashes.length
    await wrapper.find('button[aria-label="Refresh"]').trigger('click')
    await flushPromises()
    expect(calls.crashes.length).toBeGreaterThan(before)

    const clear = wrapper.findAll('button').find(button => button.text() === 'Clear')
    await clear!.trigger('click')
    await flushPromises()
    expect(wrapper.findAll('button').some(button => button.text() === 'Clear')).toBe(false)
  })

  it('copies a selection as JSON and opens a crash in the slide-over', async () => {
    const wrapper = await mountAt('/logs?view=crashes')
    await vi.waitFor(() => expect(wrapper.text()).toContain('60 crashes'))
    await emitModel(wrapper, 'UTable', { c1: true }, 0, 'rowSelection')
    await flushPromises()
    expect(wrapper.text()).toContain('Copy JSON (1)')

    const row = wrapper.findAll('tbody tr').find(tr => tr.text().includes('Unclean shutdown'))
    await row!.trigger('click')
    await flushPromises()
    expect(document.body.textContent).toContain('Ingestor ·')
  })
})

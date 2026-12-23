import type { ProcessIterationReadModel, ProcessRunReadModel } from '#site-shared/contract/api'
import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { getQuery } from 'h3'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import ProcessesPage from '~/pages/processes.vue'
import { CATALOG } from '../pipeline-chain/catalog'
import { emitModel, pageStubs } from './page-stubs'

vi.mock('../../node_modules/nuxt-charts/dist/runtime/vue-chrts.js', async () => (await import('./page-stubs')).chartStubs)

// The Processes page in the running app: the runs tab's filters, rollup and paged
// history, the live strip, the slide-overs, and the one navbar button that refreshes
// whichever tab is open (`?view=`).

const run = (overrides: Partial<ProcessRunReadModel> = {}): ProcessRunReadModel => ({
  id: 'r1',
  processName: 'MatchIngestion',
  startedAtUtc: '2026-10-25T10:00:00Z',
  finishedAtUtc: '2026-10-25T10:01:00Z',
  durationMs: 60_000,
  status: 'Succeeded',
  error: null,
  host: 'ingestor-1',
  jobMode: null,
  lastHeartbeatAtUtc: null,
  summary: null,
  baseline: null,
  ...overrides,
} as ProcessRunReadModel)

const iteration: ProcessIterationReadModel = {
  iterationId: 'i1',
  startedAtUtc: '2026-10-25T10:00:00Z',
  lastActivityAtUtc: '2026-10-25T10:05:00Z',
  isRunning: false,
  jobMode: null,
  runs: [run()],
}

const { calls } = vi.hoisted(() => ({ calls: { runs: [] as Record<string, unknown>[], rollup: [] as Record<string, unknown>[], usage: 0, latency: 0 } }))
registerEndpoint('/api/ops/pipeline', () => CATALOG)
registerEndpoint('/api/ops/process-runs', (event) => {
  calls.runs.push(getQuery(event))
  return { runs: [run()], total: 120, page: 1, pageSize: 50 }
})
registerEndpoint('/api/ops/process-runs/rollup', (event) => {
  calls.rollup.push(getQuery(event))
  return []
})
registerEndpoint('/api/ops/process-iterations', () => ({ iterations: [iteration], total: 1, page: 1, pageSize: 8 }))
registerEndpoint('/api/ops/process-iterations/latest', () => [iteration])
registerEndpoint('/api/ops/riot-usage', () => {
  calls.usage++
  return {
    window: '24h',
    sinceUtc: '2026-10-24T10:00:00Z',
    generatedAtUtc: '2026-10-25T10:00:00Z',
    totalCalls: 30,
    totalErrors: 1,
    errorRate: 1 / 30,
    avgLatencyMs: 120,
    endpoints: [],
    statusCodes: [],
    callerBreakdown: [{ caller: 'MatchIngestion', calls: 20, errors: 1 }, { caller: 'Seeder', calls: 10, errors: 0 }],
    timeSeries: [{ bucketUtc: '2026-10-25T09:00:00Z', calls: 30, errors: 1, retries: 2 }],
    headroom: null,
  }
})
registerEndpoint('/api/ops/ingestor-metrics', () => ({
  window: '24h',
  sinceUtc: '2026-10-24T10:00:00Z',
  generatedAtUtc: '2026-10-25T10:00:00Z',
  retentionDays: 30,
  oldestRetainedUtc: null,
  instruments: [{
    name: 'riot.rate_limit.wait',
    kind: 'histogram',
    unit: 'ms',
    description: 'Time spent waiting on the limiter.',
    count: 4,
    sum: 2000,
    max: 900,
    series: [{ tags: {}, count: 4, sum: 2000, mean: 500, max: 900, lastRecordedAtUtc: '2026-10-25T09:59:00Z' }],
  }],
}))
registerEndpoint('/api/ops/request-latency', () => {
  calls.latency++
  return { window: '24h', sinceUtc: '2026-10-24T10:00:00Z', generatedAtUtc: '2026-10-25T10:00:00Z', routes: [] }
})

beforeEach(() => {
  calls.runs = []
  calls.rollup = []
  calls.usage = 0
  calls.latency = 0
})

async function mountAt(route: string) {
  const wrapper = await mountSuspended(ProcessesPage, { route, global: { stubs: pageStubs } })
  await flushPromises()
  return wrapper
}

const refreshButton = (wrapper: Awaited<ReturnType<typeof mountAt>>) => wrapper.find('button[aria-label="Refresh"]')

/** Clicks the navbar refresh once the tab's first reads have settled (a loading button is disabled). */
async function clickRefresh(wrapper: Awaited<ReturnType<typeof mountAt>>) {
  await vi.waitFor(() => expect(refreshButton(wrapper).attributes('disabled')).toBeUndefined())
  await refreshButton(wrapper).trigger('click')
  await flushPromises()
}

interface ProcessesVm {
  filters: { processName: string, status: string, since: string }
  iterationsFilters: { lane: string }
  page: number
  detailOpen: boolean
  selectedRun: ProcessRunReadModel | null
  iterationDetailOpen: boolean
  selectedIteration: ProcessIterationReadModel | null
  livePaused: boolean
  openDetail: (run: ProcessRunReadModel) => void
  openIterationDetail: (iteration: ProcessIterationReadModel) => void
}

describe('the Processes page, runs tab', () => {
  it('reads the runs and the rollup for the same process and window, and filters both', async () => {
    const wrapper = await mountAt('/processes')
    const vm = wrapper.vm as unknown as ProcessesVm
    expect(calls.runs.at(-1)).toEqual({ page: '1', pageSize: '50' })
    expect(calls.rollup.at(-1)).toEqual({})

    await emitModel(wrapper, 'UInput', 'Match', 'Process name')
    await emitModel(wrapper, 'USelect', 'Failed', 'Status')
    await emitModel(wrapper, 'USelect', '24h', 'Since')
    await vi.waitFor(() => expect(calls.runs.at(-1)).toMatchObject({ processName: 'Match', status: 'Failed', page: '1' }))
    await vi.waitFor(() => expect(calls.rollup.at(-1)).toMatchObject({ processName: 'Match' }))
    expect(calls.rollup.at(-1)?.since).toBeTypeOf('string')
    await flushPromises()
    const clear = wrapper.findAll('button').find(button => button.text() === 'Clear')
    expect(clear).toBeDefined()
    await clear!.trigger('click')
    expect(vm.filters).toEqual({ processName: '', status: 'all', since: 'all' })
  })

  it('refreshes the table and the live blocks from the navbar, and pauses the live strip', async () => {
    const wrapper = await mountAt('/processes')
    const vm = wrapper.vm as unknown as ProcessesVm
    const runsBefore = calls.runs.length
    const rollupBefore = calls.rollup.length
    await clickRefresh(wrapper)
    expect(calls.runs.length).toBeGreaterThan(runsBefore)
    expect(calls.rollup.length).toBeGreaterThan(rollupBefore)

    await wrapper.find('button[aria-label="Pause live refresh"]').trigger('click')
    expect(vm.livePaused).toBe(true)
    expect(wrapper.find('button[aria-label="Resume live refresh"]').exists()).toBe(true)
  })

  it('opens a run and an iteration in their slide-overs, and filters the iterations by lane', async () => {
    const wrapper = await mountAt('/processes')
    const vm = wrapper.vm as unknown as ProcessesVm
    vm.openDetail(run({ id: 'r1', status: 'Running' }))
    await flushPromises()
    expect(vm.detailOpen).toBe(true)
    // Read back from the live feeds: the run as they last reported it.
    expect(vm.selectedRun?.status).toBe('Succeeded')

    vm.openIterationDetail(iteration)
    await flushPromises()
    expect(vm.iterationDetailOpen).toBe(true)
    expect(vm.selectedIteration?.iterationId).toBe('i1')

    await emitModel(wrapper, 'ProcessesRecentIterations', 'fetch', 0, 'lane')
    expect(vm.iterationsFilters.lane).toBe('fetch')
    await emitModel(wrapper, 'ProcessesRunsTable', 2, 0, 'page')
    await flushPromises()
    expect(calls.runs.at(-1)).toMatchObject({ page: '2' })
  })
})

describe('the Processes page, other tabs', () => {
  it('draws the Riot API tab and refreshes its reads from the navbar', async () => {
    const wrapper = await mountAt('/processes?view=riot-api')
    await vi.waitFor(() => expect(wrapper.text()).toContain('Consumption by caller'))
    expect(wrapper.find('button[aria-label="Pause live refresh"]').exists()).toBe(false)
    const before = calls.usage
    await clickRefresh(wrapper)
    expect(calls.usage).toBeGreaterThan(before)
  })

  it('draws the Scrapers tab and refreshes it from the navbar', async () => {
    const wrapper = await mountAt('/processes?view=scrapers')
    const before = calls.runs.length
    await clickRefresh(wrapper)
    expect(calls.runs.length).toBeGreaterThan(before)
  })

  it('draws the Performance tab and refreshes it from the navbar', async () => {
    const wrapper = await mountAt('/processes?view=performance')
    const before = calls.latency
    await clickRefresh(wrapper)
    expect(calls.latency).toBeGreaterThan(before)
  })

  it('switches tab through the route', async () => {
    const wrapper = await mountAt('/processes')
    const router = useRouter()
    const tab = wrapper.findAll('[role="tab"]').find(item => item.text() === 'Scrapers')
    await tab!.trigger('mousedown', { button: 0 })
    await vi.waitFor(() => expect(router.currentRoute.value.query.view).toBe('scrapers'))
  })
})

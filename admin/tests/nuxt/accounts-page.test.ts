import type { CandidateRowReadModel, SeedRequestReadModel } from '#site-shared/contract/api'
import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { getQuery } from 'h3'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import AccountsPage from '~/pages/accounts.vue'
import { emitModel, pageStubs } from './page-stubs'

vi.mock('../../node_modules/nuxt-charts/dist/runtime/vue-chrts.js', async () => (await import('./page-stubs')).chartStubs)

// The Accounts hub in the running app: one tab per panel (`?view=`), the candidates
// and seed-request lists with their filters, and the navbar refresh driving the open tab.

const candidate = (overrides: Partial<CandidateRowReadModel> = {}): CandidateRowReadModel => ({
  id: 'k1',
  platformId: 'EUW1',
  puuid: 'puuid-1',
  gameName: 'Caps',
  tagLine: 'G2',
  championId: 1,
  championPoints: 100_000,
  championRankInMasteryTop: 1,
  score: 0.875,
  status: 'Validated',
  discoveredAtUtc: '2026-10-20T10:00:00Z',
  scoredAtUtc: null,
  validatedAtUtc: '2026-10-21T10:00:00Z',
  lastPlayTimeUtc: '2026-10-25T10:00:00Z',
  ...overrides,
} as CandidateRowReadModel)

const seed = (overrides: Partial<SeedRequestReadModel> = {}): SeedRequestReadModel => ({
  id: 's1',
  gameName: 'Faker',
  tagLine: 'KR1',
  platformId: 'KR',
  status: 'Completed',
  error: null,
  requestedAtUtc: '2026-10-25T10:00:00Z',
  processedAtUtc: null,
  resolvedPuuid: null,
  resolvedRiotAccountId: null,
  ...overrides,
} as SeedRequestReadModel)

const { calls } = vi.hoisted(() => ({ calls: { candidates: [] as Record<string, unknown>[], seeds: [] as Record<string, unknown>[], funnel: 0 } }))
registerEndpoint('/api/ops/candidates', (event) => {
  calls.candidates.push(getQuery(event))
  return { candidates: [candidate(), candidate({ id: 'k2', gameName: null, tagLine: null, status: 'New', championId: 999_999 })], total: 10_000, totalCapped: true, page: 1, pageSize: 25 }
})
registerEndpoint('/api/ops/candidates/funnel', () => {
  calls.funnel++
  const bucket = (day: string, scored: number) => ({ bucket: day, intakeLadder: 40, intakeHarvest: 20, intakeManual: 2, scored, promoted: 10, validated: 5, demoted: 1, runs: 6 })
  return { buckets: [bucket('2026-10-24T00:00:00Z', 60), bucket('2026-10-25T00:00:00Z', 50)], windowDays: 30, retentionDays: 14, earliestRunAtUtc: null, validatedFirstMeasuredAtUtc: null }
})
registerEndpoint('/api/ops/accounts/seed', (event) => {
  calls.seeds.push(getQuery(event))
  return { requests: [seed(), seed({ id: 's2', status: 'Failed', error: 'Riot ID not found' })], total: 80, page: 1, pageSize: 25 }
})

beforeEach(() => {
  calls.candidates = []
  calls.seeds = []
  calls.funnel = 0
})

async function mountAt(route: string) {
  const wrapper = await mountSuspended(AccountsPage, { route, global: { stubs: pageStubs } })
  await flushPromises()
  return wrapper
}

async function clickRefresh(wrapper: Awaited<ReturnType<typeof mountAt>>) {
  const button = () => wrapper.find('button[aria-label="Refresh"]')
  await vi.waitFor(() => expect(button().attributes('disabled')).toBeUndefined())
  await button().trigger('click')
  await flushPromises()
}

describe('the Accounts hub, Pipeline tab', () => {
  it('lists the candidates with a capped total, filters them and refreshes every card', async () => {
    const wrapper = await mountAt('/accounts')
    await vi.waitFor(() => expect(wrapper.text()).toContain('10,000+ total'))
    await vi.waitFor(() => expect(wrapper.text()).toContain('80 ladder · 40 harvest · 4 manual seed'))
    expect(wrapper.text()).toContain('Run history is kept 14 days')
    expect(wrapper.text()).toContain('Caps')
    expect(wrapper.text()).toContain('0.88')

    await emitModel(wrapper, 'UInput', 'caps', 'Search candidates')
    await emitModel(wrapper, 'USelect', 'Queued', 'Status')
    await emitModel(wrapper, 'USelect', 'EUW1', 'Region')
    await vi.waitFor(() => expect(calls.candidates.at(-1)).toMatchObject({ search: 'caps', status: 'Queued', region: 'EUW1', page: '1' }))
    // The pager is gone while a new filter's page loads; it comes back with the answer.
    await vi.waitFor(() => emitModel(wrapper, 'UPagination', 2, 0, 'page'))
    await vi.waitFor(() => expect(calls.candidates.at(-1)).toMatchObject({ page: '2' }))

    const clear = wrapper.findAll('button').find(button => button.text() === 'Clear')
    await clear!.trigger('click')
    await flushPromises()
    expect(wrapper.findAll('button').some(button => button.text() === 'Clear')).toBe(false)

    const candidates = calls.candidates.length
    const funnel = calls.funnel
    await clickRefresh(wrapper)
    expect(calls.candidates.length).toBeGreaterThan(candidates)
    expect(calls.funnel).toBeGreaterThan(funnel)
  })

  it('opens a candidate\'s detail from its row', async () => {
    const wrapper = await mountAt('/accounts')
    await vi.waitFor(() => expect(wrapper.text()).toContain('Caps'))
    const row = wrapper.findAll('tbody tr').find(tr => tr.text().includes('Caps'))
    await row!.trigger('click')
    await vi.waitFor(() => expect(useRouter().currentRoute.value.query.candidate).toBe('k1'))
  })
})

describe('the Accounts hub, Add mains tab', () => {
  it('lists the seed requests, tints the failed ones, filters them and refreshes', async () => {
    const wrapper = await mountAt('/accounts?view=seed')
    await vi.waitFor(() => expect(wrapper.text()).toContain('80 requests'))
    expect(wrapper.text()).toContain('Riot ID not found')
    expect(wrapper.find('tr.bg-error\\/5').exists()).toBe(true)

    await emitModel(wrapper, 'UInput', 'faker', 'Riot ID')
    await emitModel(wrapper, 'USelect', 'Failed', 'Status')
    await emitModel(wrapper, 'USelect', 'KR', 'Region')
    await vi.waitFor(() => expect(calls.seeds.at(-1)).toMatchObject({ search: 'faker', status: 'Failed', region: 'KR' }))
    // The pager is gone while a new filter's page loads; it comes back with the answer.
    await vi.waitFor(() => emitModel(wrapper, 'UPagination', 2, 0, 'page'))
    await vi.waitFor(() => expect(calls.seeds.at(-1)).toMatchObject({ page: '2' }))

    const clear = wrapper.findAll('button').find(button => button.text() === 'Clear')
    await clear!.trigger('click')
    await flushPromises()

    const before = calls.seeds.length
    await clickRefresh(wrapper)
    expect(calls.seeds.length).toBeGreaterThan(before)
  })
})

describe('the Accounts hub, tabs', () => {
  it('opens the Trace tab from the tab list', async () => {
    const wrapper = await mountAt('/accounts')
    await emitModel(wrapper, 'UTabs', 'trace')
    await vi.waitFor(() => expect(useRouter().currentRoute.value.query.view).toBe('trace'))
  })
})

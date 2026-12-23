import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { createError, getQuery } from 'h3'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import OverviewPage from '~/pages/index.vue'
import { emitModel, pageStubs } from './page-stubs'

vi.mock('../../node_modules/nuxt-charts/dist/runtime/vue-chrts.js', async () => (await import('./page-stubs')).chartStubs)

// The Overview in the running app: the totals and the verdict strip the navbar refreshes,
// and the cards that own their reads — matches over time, matches ingested with its run
// totals and retention note, the candidate pipeline and the top champions.

const { state } = vi.hoisted(() => ({
  state: { overview: 0, ingested: [] as Record<string, unknown>[], overTime: [] as Record<string, unknown>[], failIngested: false, failChampions: false },
}))
registerEndpoint('/api/ops/stats/overview', () => {
  state.overview++
  return {
    trackedAccounts: 1200,
    totalMatches: 50_000,
    totalParticipants: 500_000,
    candidatesByStatus: { New: 5, Scored: 10, Queued: 3, Processing: 1, Validated: 40 },
    totalMains: 300,
    totalOtps: 40,
    distinctChampionsWithGames: 160,
    distinctChampionsWithMains: 120,
    matchesLast7Days: 4000,
    matchesLast30Days: 16_000,
    estimatesUnknownReason: null,
    computedAtUtc: '2026-10-25T10:00:00Z',
  }
})
registerEndpoint('/api/ops/stats/matches-over-time', (event) => {
  state.overTime.push(getQuery(event))
  return [{ bucket: '2026-10-01T00:00:00Z', matches: 900 }, { bucket: '2026-11-01T00:00:00Z', matches: 1100 }]
})
registerEndpoint('/api/ops/stats/matches-ingested', (event) => {
  state.ingested.push(getQuery(event))
  if (state.failIngested) {
    throw createError({ statusCode: 500, statusMessage: 'down' })
  }
  return {
    buckets: [
      { bucket: '2026-10-24T00:00:00Z', matchesInserted: 300, runs: 4, matchesSkipped: 20, timelinesUpdated: 280 },
      { bucket: '2026-10-25T00:00:00Z', matchesInserted: 200, runs: 3, matchesSkipped: 10, timelinesUpdated: 190 },
    ],
    windowDays: 90,
    retentionDays: 30,
    earliestRunAtUtc: null,
  }
})
registerEndpoint('/api/ops/stats/champions', () => {
  if (state.failChampions) {
    throw createError({ statusCode: 500, statusMessage: 'down' })
  }
  return [{ championId: 1, games: 120 }, { championId: 2, games: 80 }]
})

beforeEach(() => {
  state.overview = 0
  state.ingested = []
  state.overTime = []
  state.failIngested = false
  state.failChampions = false
})

async function mountOverview() {
  const wrapper = await mountSuspended(OverviewPage, { route: '/', global: { stubs: pageStubs } })
  await flushPromises()
  return wrapper
}

describe('the Overview page', () => {
  it('draws the ingestion totals and says when the window outruns the run history', async () => {
    const wrapper = await mountOverview()
    await vi.waitFor(() => expect(wrapper.text()).toContain('500 inserted'))
    expect(wrapper.text()).toContain('7 runs')
    expect(wrapper.text()).toContain('30 skipped')
    expect(wrapper.text()).toContain('470 timelines updated')
    expect(wrapper.text()).toContain('Run history is kept 30 days, so the series stops there rather than at the requested 90.')
    expect(wrapper.text()).toContain('Candidate pipeline')
  })

  it('re-reads the ingestion and the game-date series when their selects move', async () => {
    const wrapper = await mountOverview()
    await emitModel(wrapper, 'USelect', 'week', 'Ingestion bucket granularity')
    await emitModel(wrapper, 'USelect', 7, 'Ingestion window')
    await vi.waitFor(() => expect(state.ingested.at(-1)).toEqual({ granularity: 'week', windowDays: '7' }))

    const overTime = state.overTime.length
    await emitModel(wrapper, 'USelect', 'patch')
    await vi.waitFor(() => expect(state.overTime.length).toBeGreaterThan(overTime))
  })

  it('says when the ingestion or the champion reads failed', async () => {
    state.failIngested = true
    state.failChampions = true
    const wrapper = await mountOverview()
    await vi.waitFor(() => expect(wrapper.text()).toContain('Failed to load ingestion throughput'))
    expect(wrapper.text()).toContain('Failed to load champion stats')
  })

  it('refreshes the totals from the navbar and pauses the verdict strip', async () => {
    const wrapper = await mountOverview()
    const button = () => wrapper.find('button[aria-label="Refresh"]')
    await vi.waitFor(() => expect(button().attributes('disabled')).toBeUndefined())
    const before = state.overview
    await button().trigger('click')
    await flushPromises()
    expect(state.overview).toBeGreaterThan(before)

    await wrapper.find('button[aria-label="Pause live refresh"]').trigger('click')
    expect(wrapper.find('button[aria-label="Resume live refresh"]').exists()).toBe(true)
  })
})

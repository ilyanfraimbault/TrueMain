import type { DbStorageHistoryReadModel, IngestorMetricsReadModel } from '#site-shared/contract/api'
import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it, vi } from 'vitest'
import DatabaseGrowth from '~/components/database/DatabaseGrowth.vue'
import ProcessesIngestorMeter from '~/components/processes/ProcessesIngestorMeter.vue'
import { emitModel } from './page-stubs'

vi.mock('../../node_modules/nuxt-charts/dist/runtime/vue-chrts.js', async () => (await import('./page-stubs')).chartStubs)

// Two panels that only draw what they are handed: the database's growth (disk size,
// rows added per day, the fastest-growing tables) and the Ingestor's own meter.

const day = (dateUtc: string, rowEstimate: number) => ({
  dateUtc,
  databaseBytes: 1e9,
  postgresBytes: 8e8,
  mongoBytes: 2e8,
  totalBytes: 1e9,
  rowEstimate,
})

const history = (overrides: Partial<DbStorageHistoryReadModel> = {}): DbStorageHistoryReadModel => ({
  daily: [day('2026-10-23T00:00:00Z', 1000), day('2026-10-24T00:00:00Z', 1500), day('2026-10-25T00:00:00Z', 1400)],
  tables: [
    { engine: 'postgres', tableName: 'matches', points: [], currentBytes: 5e8, bytesPerDay: 1e6, rowsPerDay: 1200, growthRate: 0.05 },
    { engine: 'mongo', tableName: 'logs', points: [], currentBytes: 1e8, bytesPerDay: -2e5, rowsPerDay: -40, growthRate: null },
  ],
  engines: ['postgres', 'mongo'],
  comparableDays: 3,
  forecast: null,
  forecastAbsence: null,
  forecastMinimumDays: 3,
  ...overrides,
} as unknown as DbStorageHistoryReadModel)

describe('DatabaseGrowth', () => {
  it('draws both series and signs each table\'s daily rows', async () => {
    const wrapper = await mountSuspended(DatabaseGrowth, { props: { history: history(), pending: false, windowDays: 30 } })
    expect(wrapper.findAll('[data-plot]').map(plot => plot.attributes('data-rows'))).toEqual(['3', '2'])
    expect(wrapper.text()).toContain('+1,200 rows/d')
    expect(wrapper.text()).toContain('-40 rows/d')
    await emitModel(wrapper, 'USelect', 90)
    expect(wrapper.emitted('update:windowDays')).toEqual([[90]])
  })

  it('asks for more snapshots before drawing the rows added per day', async () => {
    const wrapper = await mountSuspended(DatabaseGrowth, { props: { history: history({ daily: [day('2026-10-25T00:00:00Z', 10)], tables: [] }), pending: false, windowDays: 30 } })
    expect(wrapper.text()).toContain('Needs at least three days of snapshots')
    expect(wrapper.text()).not.toContain('Growth by table')
  })
})

const metrics = (instruments: IngestorMetricsReadModel['instruments']): IngestorMetricsReadModel => ({
  window: '24h',
  sinceUtc: '2026-10-24T10:00:00Z',
  generatedAtUtc: '2026-10-25T10:00:00Z',
  retentionDays: 30,
  oldestRetainedUtc: '2026-10-01T00:00:00Z',
  instruments,
})

describe('ProcessesIngestorMeter', () => {
  it('sums a counter under its unit, and a unitless one bare', async () => {
    const wrapper = await mountSuspended(ProcessesIngestorMeter, {
      props: {
        metrics: metrics([
          { name: 'ingestor.run.failures', kind: 'counter', unit: '{failure}', description: null, count: 3, sum: 3, max: 1, series: [{ tags: { process: 'Harvest' }, count: 3, sum: 3, mean: 1, max: 1, lastRecordedAtUtc: '2026-10-25T09:00:00Z' }] },
          { name: 'riot.retries', kind: 'counter', unit: null, description: null, count: 1, sum: 1, max: 1, series: [] },
        ]),
      },
    })
    expect(wrapper.text()).toContain('3 failures')
    expect(wrapper.text()).toContain('process=Harvest')
  })
})

import type { AggregateFreshnessReadModel, LaneDutyCycleReadModel, RiotQuotaReadModel } from '#site-shared/contract/api'
import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import DataQualityFreshnessBreakdown from '~/components/DataQualityFreshnessBreakdown.vue'
import ProcessesRiotLaneDuty from '~/components/processes/ProcessesRiotLaneDuty.vue'
import ProcessesRiotQuota from '~/components/processes/ProcessesRiotQuota.vue'

// The spans these panels print, pinned on what an operator reads: each one is a duration
// the portal humanises on its single ladder, so the same span reads the same on every page.

registerEndpoint('/api/static/champions', () => [])

const freshness = (ages: number[]): AggregateFreshnessReadModel => ({
  patches: ['16.1'],
  championCount: ages.length,
  staleChampionCount: 0,
  staleAfterHours: 24,
  champions: ages.map((ageHours, index) => ({
    championId: index + 1,
    patch: '16.1',
    lastAggregatedAtUtc: '2026-12-01T00:00:00Z',
    ageHours,
    scopeRows: 1,
    status: 'green',
  })),
} as AggregateFreshnessReadModel)

const lane = (busyHours: number): LaneDutyCycleReadModel => ({
  lane: `lane-${busyHours}`,
  dutyCycle: 0.5,
  busyHours,
  runs: 3,
  processes: [],
})

const quota = (coveredHours: number): RiotQuotaReadModel => ({
  window: '24h',
  sinceUtc: '2026-12-01T00:00:00Z',
  generatedAtUtc: '2026-12-02T00:00:00Z',
  coverageStartUtc: '2026-12-01T00:00:00Z',
  coveredHours,
  retentionDays: null,
  oldestRetainedUtc: null,
  routes: [],
  lanes: [],
})

describe('DataQualityFreshnessBreakdown', () => {
  it('reads each champion\'s aggregate age', async () => {
    const wrapper = await mountSuspended(DataQualityFreshnessBreakdown, {
      props: { freshness: freshness([0.5, 12.3, 30, 84]), pending: false, error: null },
    })
    const ages = wrapper.findAll('li > span').map(span => span.text())
    expect(ages).toEqual(['0.5 h ago', '12.3 h ago', '30.0 h ago', '3.5 d ago'])
  })
})

describe('ProcessesRiotLaneDuty', () => {
  it('reads each lane\'s busy time', async () => {
    const wrapper = await mountSuspended(ProcessesRiotLaneDuty, {
      props: { lanes: [lane(0.25), lane(3.4), lane(12.6), lane(30)] },
    })
    const busy = wrapper.findAll('p.text-xs').map(line => line.text().split(' busy')[0])
    expect(busy).toEqual(['0.3h', '3.4h', '13h', '30h'])
  })
})

describe('ProcessesRiotQuota', () => {
  it.each([
    [12.5, '12.5 hours'],
    [72, '3.0 days'],
  ])('states the %s covered hours as %s', async (coveredHours, label) => {
    const wrapper = await mountSuspended(ProcessesRiotQuota, { props: { quota: quota(coveredHours) } })
    expect(wrapper.text()).toContain(`Per-host figures cover ${label} since`)
  })
})

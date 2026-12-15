import type { FlaggedMatchReadModel } from '#site-shared/contract/api'
import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { getQuery } from 'h3'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import DataQualityGroupTable from '~/components/DataQualityGroupTable.vue'
import { DATA_QUALITY_ISSUE_META, dataQualityQueueLabel } from '~/utils/data-quality'
import { emitModel } from './page-stubs'

// One issue's flagged matches on the Data Quality page: its own paged read, pinned to its
// issue and the page's shared filters, back to page 1 when those move.

const match = (overrides: Partial<FlaggedMatchReadModel> = {}): FlaggedMatchReadModel => ({
  matchId: 'EUW1_1',
  platformId: 'EUW1',
  queueId: 420,
  gameStartTimeUtc: '2026-10-25T10:00:00Z',
  gameDurationSeconds: 1800,
  timelineIngested: false,
  participantCount: 9,
  expectedParticipantCount: 10,
  issues: ['missingTimeline', 'wrongParticipantCount'],
  ...overrides,
} as FlaggedMatchReadModel)

const { queries } = vi.hoisted(() => ({ queries: [] as Record<string, unknown>[] }))
registerEndpoint('/api/ops/data-quality/incomplete-matches', (event) => {
  queries.push(getQuery(event))
  return {
    groups: [{ issueType: 'missingTimeline', count: 45, matches: [match(), match({ matchId: 'EUW1_2', participantCount: 10, expectedParticipantCount: null, issues: ['missingTimeline'] })] }],
    total: 45,
    page: 1,
    pageSize: 20,
    staleTimelineThresholdHours: 24,
  }
})

beforeEach(() => {
  queries.length = 0
})

async function mountTable(baseFilters: Record<string, unknown> = { queue: 420 }) {
  const wrapper = await mountSuspended(DataQualityGroupTable, {
    props: { issueType: 'missingTimeline', count: 40, baseFilters, pageSize: 20, meta: DATA_QUALITY_ISSUE_META, queueLabel: dataQualityQueueLabel },
  })
  await flushPromises()
  return wrapper
}

describe('DataQualityGroupTable', () => {
  it('reads its own issue under the shared filters and draws the other issues each match has', async () => {
    const wrapper = await mountTable()
    await vi.waitFor(() => expect(wrapper.text()).toContain('EUW1_1'))
    expect(queries.at(-1)).toEqual({ queue: '420', issue: 'missingTimeline', page: '1', pageSize: '20' })
    expect(wrapper.text()).toContain('9\u00A0/\u00A010')
    expect(wrapper.text()).toContain(DATA_QUALITY_ISSUE_META.wrongParticipantCount.label)
    // The live count wins over the overview's: 45 matches, three pages.
    expect(wrapper.text()).toContain('Page 1 of 3')
  })

  it('pages on its own, back to page 1 when the shared filters move, and reports a row click', async () => {
    const wrapper = await mountTable()
    await emitModel(wrapper, 'ServerPagination', 2, 0, 'page')
    await vi.waitFor(() => expect(queries.at(-1)).toMatchObject({ page: '2' }))

    await wrapper.setProps({ baseFilters: { queue: 440 } })
    await vi.waitFor(() => expect(queries.at(-1)).toMatchObject({ queue: '440', page: '1' }))

    // A filter never read before: the rows are its own, once they land.
    await vi.waitFor(() => expect(wrapper.find('tbody').text()).toContain('EUW1_2'))
    const row = wrapper.findAll('tbody tr').find(tr => tr.text().includes('EUW1_2'))
    await row!.trigger('click')
    expect(wrapper.emitted('select')).toEqual([['EUW1_2']])
  })
})

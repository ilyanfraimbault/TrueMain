import type { LogEntryReadModel } from '#site-shared/contract/api'
import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { describe, expect, it, vi } from 'vitest'
import type { Component } from 'vue'
import CrashesPanel from '~/components/CrashesPanel.vue'
import LogsTable from '~/components/LogsTable.vue'
import UserMenu from '~/components/UserMenu.vue'
import AccountsPipelineCandidates from '~/components/accounts/AccountsPipelineCandidates.vue'
import AccountsSeedQueue from '~/components/accounts/AccountsSeedQueue.vue'
import ProcessesHealthGrid from '~/components/processes/ProcessesHealthGrid.vue'
import ProcessesRiotQuotaHosts from '~/components/processes/ProcessesRiotQuotaHosts.vue'
import ProcessesRunsTable from '~/components/processes/ProcessesRunsTable.vue'

registerEndpoint('/api/ops/accounts/seed', () => ({ requests: [], total: 0 }))
registerEndpoint('/api/ops/candidates', () => ({ candidates: [], total: 0, totalCapped: false }))
registerEndpoint('/api/ops/crashes', () => ({ entries: [], total: 0, processes: [], sources: [] }))

// The portal is dark-only (#2721): no colour-mode switch anywhere, and every
// "nothing here" state is a `UEmpty` (#2731).

const logsProps = (level: string) => ({
  entries: [] as LogEntryReadModel[],
  pending: false,
  total: 0,
  level,
  selectedCount: 0,
  selectionJson: '[]',
  rowSelection: {},
})

describe('dark-only', () => {
  it('offers no Appearance entry in the user menu', async () => {
    const wrapper = await mountSuspended(UserMenu)
    const menu = wrapper.findComponent({ name: 'UDropdownMenu' })
    const labels = (menu.props('items') as { label?: string }[][]).flat().map(item => item.label)
    expect(labels).not.toContain('Appearance')
    expect(labels).toContain('Logout')
  })
})

describe('empty states', () => {
  it('offers the way back to every level when a severity filter emptied the logs', async () => {
    const wrapper = await mountSuspended(LogsTable, { props: logsProps('Error') })
    const empty = wrapper.findComponent({ name: 'UEmpty' })
    expect(empty.text()).toContain('No log entries match these filters.')
    const button = empty.findAll('button').find(b => b.text() === 'Show all levels')
    expect(button).toBeDefined()
    await button!.trigger('click')
    expect(wrapper.emitted('showAllLevels')).toHaveLength(1)
  })

  it('drops the action once every level is already shown', async () => {
    const wrapper = await mountSuspended(LogsTable, { props: logsProps('all') })
    const empty = wrapper.findComponent({ name: 'UEmpty' })
    expect(empty.text()).toContain('No log entries match these filters.')
    expect(empty.find('button').exists()).toBe(false)
  })

  it('frames a free-standing empty state with the outline variant', async () => {
    const wrapper = await mountSuspended(ProcessesHealthGrid, { props: { rollup: [], pending: false, allTime: false } })
    const empty = wrapper.findComponent({ name: 'UEmpty' })
    expect(empty.props('variant')).toBe('outline')
    expect(empty.text()).toContain('No process runs recorded yet.')
  })

  it.each([
    [false, 'No runs recorded yet.', undefined],
    [true, 'No runs match these filters.', 'i-lucide-filter-x'],
  ])('says why the runs table is empty (filters: %s)', async (hasActiveFilters, text, icon) => {
    const wrapper = await mountSuspended(ProcessesRunsTable, {
      props: { runs: [], total: 0, pending: false, pageSize: 25, hasActiveFilters, allTime: true, page: 1 },
    })
    const empty = wrapper.findComponent({ name: 'UEmpty' })
    expect(empty.text()).toContain(text)
    expect(empty.props('icon')).toBe(icon)
  })

  it('says when no call reached a host family', async () => {
    const wrapper = await mountSuspended(ProcessesRiotQuotaHosts, { props: { title: 'Regional hosts', info: 'Info.', routes: [] } })
    expect(wrapper.findComponent({ name: 'UEmpty' }).text()).toContain('No calls to these hosts in this window.')
  })

  it.each<[string, Component, string]>([
    ['the seed queue', AccountsSeedQueue, 'No seed requests yet.'],
    ['the pipeline candidates', AccountsPipelineCandidates, 'No candidates match these filters.'],
    ['the crashes', CrashesPanel, 'No crashes recorded for these filters'],
  ])('says why %s list is empty once its read answers', async (_name, component, text) => {
    const wrapper = await mountSuspended(component)
    await vi.waitFor(() => expect(wrapper.findComponent({ name: 'UEmpty' }).text()).toContain(text))
  })
})

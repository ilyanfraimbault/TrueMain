import type { LogEntryReadModel } from '#site-shared/contract/api'
import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import LogsTable from '~/components/LogsTable.vue'
import UserMenu from '~/components/UserMenu.vue'
import ProcessesHealthGrid from '~/components/processes/ProcessesHealthGrid.vue'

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
})

import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import DashboardDayTotals from '../app/components/dashboard/DashboardDayTotals.vue'
import type { DaySummary } from '../app/utils/today'
import { stubReactivity } from './nuxt-stubs'

const global = { stubs: { UIcon: true, WarningDot: { props: ['text'], template: '<i data-testid="partial">{{ text }}</i>' } } }
const day: DaySummary = { games: 5, wins: 3, losses: 2, seconds: 8040, lp: 18, lpGames: 5, soloGames: 5 }
const mountDay = (summary: Partial<DaySummary> = {}) => mount(DashboardDayTotals, { props: { summary: { ...day, ...summary } }, global })

beforeEach(() => {
  stubReactivity()
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('DashboardDayTotals', () => {
  it('shows the record, the time played and the net LP', () => {
    const wrapper = mountDay()
    expect(wrapper.text()).toContain('3W – 2L')
    expect(wrapper.text()).toContain('2h 14m')
    expect(wrapper.get('[aria-label]').attributes('aria-label')).toBe('Gained 18 LP today')
    expect(wrapper.find('[data-testid="partial"]').exists()).toBe(false)
  })

  it('says a lost day in words and qualifies a partial sum', () => {
    const wrapper = mountDay({ lp: -21, lpGames: 3 })
    expect(wrapper.get('[aria-label]').attributes('aria-label')).toBe('Lost 21 LP today')
    expect(wrapper.get('[data-testid="partial"]').text()).toContain('3 of today\'s 5')
  })

  it('shows no LP on a day where none was measured', () => {
    expect(mountDay({ lp: null, lpGames: 0 }).text()).not.toContain('LP')
  })
})

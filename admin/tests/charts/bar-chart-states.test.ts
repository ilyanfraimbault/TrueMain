import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import BarChart from '~/components/charts/BarChart.vue'

// The wrapper draws its own loading and empty states, so call sites stop chaining a
// skeleton and an empty box in front of every chart.

const NcBarChart = defineComponent({ inheritAttrs: false, setup: () => () => h('div', { class: 'plot' }) })
const USkeleton = defineComponent({ setup: () => () => h('div', { class: 'skeleton' }) })
const rows = [{ label: 'Ezreal', v: 30 }]

function render(props: Record<string, unknown>) {
  return mount(BarChart, {
    props: { height: 180, yAxis: ['v'], categories: { v: { name: 'Games', color: '#fff' } }, ...props },
    global: { stubs: { NcBarChart, USkeleton } },
  })
}

describe('ChartsBarChart states', () => {
  it('shows a skeleton while loading, even with stale rows', () => {
    const wrapper = render({ data: rows, loading: true })
    expect(wrapper.find('.skeleton').exists()).toBe(true)
    expect(wrapper.find('.plot').exists()).toBe(false)
  })

  it('reads the empty message in a box of the chart height', () => {
    const wrapper = render({ data: [], emptyMessage: 'No matches in range.' })
    expect(wrapper.text()).toBe('No matches in range.')
    expect(wrapper.attributes('style')).toContain('height: 180px')
    expect(wrapper.find('.plot').exists()).toBe(false)
  })

  it('falls back to a generic empty message', () => {
    expect(render({ data: [] }).text()).toBe('No data available')
  })

  it('draws the chart once rows are in', () => {
    expect(render({ data: rows }).find('.plot').exists()).toBe(true)
  })
})

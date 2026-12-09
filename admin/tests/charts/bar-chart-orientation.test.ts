import { Orientation } from '@unovis/ts'
import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import BarChart from '~/components/charts/BarChart.vue'

// A horizontal top-N reads first-at-top (#2728): unovis draws index 0 at the bottom of
// the category axis, so the wrapper reverses the rows, and the label lookup with them.

const rows = [{ label: 'Ezreal', v: 30 }, { label: 'Jinx', v: 20 }, { label: 'Ashe', v: 10 }]
const categories = { v: { name: 'Games', color: '#fff' } }
const labelAt = (tick: number | Date) => rows[Number(tick)]?.label ?? ''

function plotted(orientation?: Orientation) {
  const seen: Record<string, any>[] = [] // eslint-disable-line @typescript-eslint/no-explicit-any
  const NcBarChart = defineComponent({
    inheritAttrs: false,
    setup(_p, { attrs }) {
      return () => {
        seen.push({ ...attrs })
        return h('div')
      }
    },
  })
  mount(BarChart, {
    props: { data: rows, height: 200, yAxis: ['v'], categories, orientation, yFormatter: labelAt },
    global: { stubs: { NcBarChart } },
  })
  return seen.at(-1)!
}

describe('ChartsBarChart orientation', () => {
  it('hands a horizontal chart its rows bottom-up, so the first row is drawn at the top', () => {
    const attrs = plotted(Orientation.Horizontal)
    expect(attrs.data.map((r: { label: string }) => r.label)).toEqual(['Ashe', 'Jinx', 'Ezreal'])
    // Index 2 is the top row on screen: the label lookup follows the reversal.
    expect([0, 1, 2].map(i => attrs['y-formatter'](i))).toEqual(['Ashe', 'Jinx', 'Ezreal'])
  })

  it('leaves a vertical chart in its own order', () => {
    const attrs = plotted(Orientation.Vertical)
    expect(attrs.data).toBe(rows)
    expect(attrs['y-formatter']).toBe(labelAt)
  })
})

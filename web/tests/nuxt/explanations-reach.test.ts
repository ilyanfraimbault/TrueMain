import { mountSuspended } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { afterEach, describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import { PageMatchup, TableSortHeader, UApp } from '#components'

// Definitions and first steps a reader reaches without a mouse (#2726).

afterEach(() => {
  document.body.innerHTML = ''
})

describe('TableSortHeader hint', () => {
  const column = { getIsSorted: () => false as const }
  const hint = 'Win rate on this lane.'

  it('puts the definition behind an info button instead of a native title', async () => {
    const wrapper = await mountSuspended(defineComponent({
      setup: () => () => h(UApp, null, () => h(TableSortHeader, { column, label: 'WR', title: 'win rate', hint })),
    }), { attachTo: document.body })

    expect(wrapper.find('button[aria-label="Sort by win rate"]').attributes('title')).toBeUndefined()
    const info = wrapper.find('button[aria-label="About win rate"]')
    const description = wrapper.find(`#${info.attributes('aria-describedby')}`)
    expect(description.text()).toBe(hint)

    await info.trigger('click')
    await flushPromises()
    expect(document.body.querySelector('[data-reka-popper-content-wrapper]')?.textContent).toContain(hint)
    wrapper.unmount()
  })

  it('keeps the native title where the column has no definition', async () => {
    const wrapper = await mountSuspended(defineComponent({
      setup: () => () => h(UApp, null, () => h(TableSortHeader, { column, label: 'Games', title: 'games' })),
    }))

    expect(wrapper.find('button[aria-label="Sort by games"]').attributes('title')).toBe('games')
    expect(wrapper.find('button[aria-label^="About"]').exists()).toBe(false)
  })
})

describe('the empty matchup page', () => {
  it('says what the tool produces and lists the three picks it needs', async () => {
    const wrapper = await mountSuspended(defineComponent({
      setup: () => () => h(UApp, null, () => h(PageMatchup)),
    }), { route: '/matchup' })

    expect(wrapper.text()).toContain('the recommended build rebuilds live from real games of that exact matchup')
    const steps = wrapper.find('[data-testid="matchup-steps"]')
    expect(steps.findAll('li').map(li => li.text())).toEqual(['Choose your role', 'Pick your champion', 'Pick your lane opponent'])
  })
})

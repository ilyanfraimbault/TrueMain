import type { Component } from 'vue'
import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { ChampionFilters, ChampionFiltersSecondary, UApp } from '#components'
import type { ChampionStaticListItem } from '~~/shared/types/static-data'

/**
 * The champion page's filter row on a phone (#2725): the global page folds its
 * population, patch and opponent into a "Filters" drawer whose trigger names a
 * pinned opponent; the player page, with only a patch beside its lanes, keeps
 * the row as it is.
 */

const champions: ChampionStaticListItem[] = [
  { championId: 39, name: 'Irelia', iconUrl: '/irelia.png' },
  { championId: 114, name: 'Fiora', iconUrl: '/fiora.png' },
]

const base = {
  selectedPatch: '16.20',
  selectedPosition: null,
  patchOptions: [{ label: '16.20', value: '16.20' }],
}

async function mountInApp(component: Component, props: Record<string, unknown>) {
  return mountSuspended(defineComponent({
    setup: () => () => h(UApp, null, () => h(component, props)),
  }))
}

describe('ChampionFilters on a phone', () => {
  it('folds the global page\'s secondary filters behind a drawer trigger', async () => {
    const wrapper = await mountInApp(ChampionFilters, {
      ...base,
      selectedEloBracket: 'MASTER_PLUS',
      truemainsOnly: true,
      opponentOptions: champions,
      selectedOpponentId: null,
    })

    const trigger = wrapper.findAll('button').find(button => button.text() === 'Filters')
    expect(trigger?.classes()).toContain('sm:hidden')
    // The inline copy stays in the row for `sm` and up, hidden below it.
    expect(wrapper.find('.hidden.sm\\:contents').exists()).toBe(true)
  })

  it('names a pinned opponent on the trigger', async () => {
    const wrapper = await mountInApp(ChampionFilters, {
      ...base,
      selectedEloBracket: 'MASTER_PLUS',
      truemainsOnly: true,
      opponentOptions: champions,
      selectedOpponentId: 114,
    })

    expect(wrapper.findAll('button').some(button => button.text() === 'Filters · vs Fiora')).toBe(true)
  })

  it('keeps the player page\'s row whole', async () => {
    const wrapper = await mountInApp(ChampionFilters, { ...base, allPositions: true })

    expect(wrapper.findAll('button').some(button => button.text().startsWith('Filters'))).toBe(false)
    expect(wrapper.find('.hidden.sm\\:contents').exists()).toBe(false)
  })
})

describe('ChampionFiltersSecondary', () => {
  it('labels each control in the drawer', async () => {
    const wrapper = await mountInApp(ChampionFiltersSecondary, {
      ...base,
      opponentOptions: champions,
      selectedOpponentId: null,
      truemainsOnly: true,
      stacked: true,
    })

    const labels = wrapper.findAll('label').map(label => label.text())
    expect(labels).toContain('Patch')
    expect(labels).toContain('Opponent')
    // The population toggle is off in this build (`populationToggle`), so its
    // label goes with it.
    expect(labels).not.toContain('Population')
  })

  it('draws no labels inline', async () => {
    const wrapper = await mountInApp(ChampionFiltersSecondary, { ...base, opponentOptions: champions })

    expect(wrapper.findAll('label')).toHaveLength(0)
    expect(wrapper.text()).toContain('vs')
  })
})

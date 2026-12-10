import type { Component } from 'vue'
import { flushPromises } from '@vue/test-utils'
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

  it('emits a picked patch and opponent, and ignores an empty patch', async () => {
    const events: Array<[string, unknown]> = []
    const wrapper = await mountInApp(ChampionFiltersSecondary, {
      ...base,
      opponentOptions: champions,
      selectedOpponentId: null,
      'onUpdate:patch': (value: unknown) => events.push(['patch', value]),
      'onUpdate:opponentChampionId': (value: unknown) => events.push(['opponent', value]),
    })

    const select = wrapper.findComponent({ name: 'USelect' })
    select.vm.$emit('update:modelValue', '')
    select.vm.$emit('update:modelValue', '16.19')
    wrapper.findComponent({ name: 'ChampionPicker' }).vm.$emit('update:championId', 114)

    expect(events).toEqual([['patch', '16.19'], ['opponent', 114]])
  })
})

describe('ChampionFilters events', () => {
  it('forwards the picks of both copies of the secondary filters', async () => {
    const events: Array<[string, unknown]> = []
    const wrapper = await mountInApp(ChampionFilters, {
      ...base,
      selectedEloBracket: 'MASTER_PLUS',
      truemainsOnly: true,
      opponentOptions: champions,
      selectedOpponentId: null,
      'onUpdate:patch': (value: unknown) => events.push(['patch', value]),
      'onUpdate:truemainsOnly': (value: unknown) => events.push(['truemainsOnly', value]),
      'onUpdate:opponentChampionId': (value: unknown) => events.push(['opponent', value]),
    })

    const inline = wrapper.findComponent(ChampionFiltersSecondary)
    inline.vm.$emit('update:patch', '16.19')
    inline.vm.$emit('update:truemainsOnly', false)
    inline.vm.$emit('update:opponentChampionId', 39)
    expect(events).toEqual([['patch', '16.19'], ['truemainsOnly', false], ['opponent', 39]])

    // The drawer's copy mounts on open and forwards the same way.
    await wrapper.findAll('button').find(button => button.text() === 'Filters')!.trigger('click')
    await flushPromises()
    const stacked = wrapper.findAllComponents(ChampionFiltersSecondary).find(copy => copy.props('stacked'))
    expect(stacked).toBeDefined()
    stacked!.vm.$emit('update:patch', '16.18')
    stacked!.vm.$emit('update:truemainsOnly', true)
    stacked!.vm.$emit('update:opponentChampionId', null)
    expect(events.slice(3)).toEqual([['patch', '16.18'], ['truemainsOnly', true], ['opponent', null]])
  })
})

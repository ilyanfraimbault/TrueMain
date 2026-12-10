import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import { ChampionListStatus, ChampionPicker, FavoriteToggle, UApp } from '#components'
import type { ChampionStaticListItem } from '#shared/types/static-data'

// The accessible names and status lines of #2752: what a screen reader hears on
// the filter rows, the champion lists and the Follow toggle.

const champions: ChampionStaticListItem[] = [
  { championId: 103, name: 'Ahri', iconUrl: 'https://ddragon.leagueoflegends.com/cdn/16.20.1/img/champion/Ahri.png' },
]

function inApp(component: object, props: Record<string, unknown>) {
  return mountSuspended(defineComponent({ setup: () => () => h(UApp, null, () => h(component, props)) }))
}

describe('ChampionPicker', () => {
  it('names its trigger by what it picks and the current choice', async () => {
    const empty = await inApp(ChampionPicker, { champions, championId: null, label: 'Opponent', placeholder: 'Any opponent' })
    expect(empty.find('[aria-label="Opponent: Any opponent"]').exists()).toBe(true)

    const chosen = await inApp(ChampionPicker, { champions, championId: 103, label: 'Opponent' })
    expect(chosen.find('[aria-label="Opponent: Ahri"]').exists()).toBe(true)
    expect(chosen.find('[aria-label="Clear the opponent"]').exists()).toBe(true)
  })

  it('keeps the trigger unnamed without a label', async () => {
    const wrapper = await inApp(ChampionPicker, { champions, championId: 103 })
    expect(wrapper.find('[aria-label^="Opponent"]').exists()).toBe(false)
    expect(wrapper.find('[aria-label="Clear champion filter"]').exists()).toBe(true)
  })
})

describe('ChampionListStatus', () => {
  it('is a status line carrying the count and the page', async () => {
    const wrapper = await mountSuspended(ChampionListStatus, { props: { total: 142, page: 2, pageSize: 50 } })
    const line = wrapper.get('[role="status"]')
    expect(line.text()).toBe('142 champions · page 2 of 3')

    await wrapper.setProps({ total: null })
    expect(wrapper.find('[role="status"]').exists()).toBe(true)
    expect(wrapper.get('[role="status"]').text()).toBe('')
  })
})

describe('FavoriteToggle with a player', () => {
  it('names the player by their Riot ID, not the slug', async () => {
    const wrapper = await mountSuspended(FavoriteToggle, { props: { gameName: 'Vexsmith', tagLine: '2104' } })
    expect(wrapper.get('button').attributes('aria-label')).toBe('Follow Vexsmith#2104')
  })
})

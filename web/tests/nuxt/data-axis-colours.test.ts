import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { defineComponent, h, type Component } from 'vue'
import { ChampionScalingChart, MatchDetailScoreboardRow, UApp } from '#components'
import type { MatchDetailParticipantReadModel } from '#shared/contract/api'
import type { RuneTreeResponse } from '#shared/types/static-data'

// A measurement takes no second hue (#1096, #2730): the scaling verdict is a
// neutral badge either way, and a death count wears its line's colour, not the
// "Defeat" red.

function mountInApp(component: Component, props: Record<string, unknown>) {
  return mountSuspended(defineComponent({ setup: () => () => h(UApp, null, () => h(component, props)) }))
}

const buckets = [
  { label: '< 25 min', winRate: 0.53, games: 400 },
  { label: '25-35 min', winRate: 0.5, games: 600 },
  { label: '> 35 min', winRate: 0.48, games: 300 },
]

describe('ChampionScalingChart verdict', () => {
  it.each([
    [0.05, 'Scales late'],
    [-0.05, 'Early game'],
  ])('reads %s as a neutral "%s" badge, never a warning or accent text', async (scalingIndex, label) => {
    const wrapper = await mountInApp(ChampionScalingChart, { buckets, scalingIndex })

    const badge = wrapper.findAll('span').find(s => s.text() === label)
    expect(badge).toBeDefined()
    expect(badge!.classes().join(' ')).not.toMatch(/text-(warning|primary)/)
    expect(wrapper.html()).not.toContain('text-warning')
  })

  it('says nothing inside the flat band', async () => {
    const wrapper = await mountInApp(ChampionScalingChart, { buckets, scalingIndex: 0.01 })

    expect(wrapper.text()).not.toMatch(/Scales late|Early game/)
  })
})

describe('MatchDetailScoreboardRow', () => {
  it('prints the deaths in the line\'s colour, not in red', async () => {
    const participant = {
      championId: 86,
      champLevel: 16,
      summoner1Id: 4,
      summoner2Id: 12,
      primaryStyleId: 8000,
      subStyleId: 8400,
      keystoneId: 8010,
      kills: 11,
      deaths: 0,
      assists: 15,
      cs: 210,
      killParticipation: 0.6,
      totalDamageDealtToChampions: 20000,
      damagePerMin: 700,
      items: [0, 0, 0, 0, 0, 0],
      trinketItemId: 0,
      roleBoundItemId: 0,
      gameName: null,
      tagLine: null,
      summonerName: 'Someone',
      rank: null,
      teamId: 100,
      win: true,
    } as unknown as MatchDetailParticipantReadModel
    const runeTree = { styles: [], perks: {}, perkStyles: {}, shardSlots: [] } as unknown as RuneTreeResponse

    const wrapper = await mountInApp(MatchDetailScoreboardRow, {
      participant,
      champion: null,
      maxDamage: 20000,
      items: {},
      summonerSpells: {},
      runeTree,
    })

    const line = wrapper.findAll('span').find(s => s.text().replace(/\s/g, '') === '11/0/15')
    expect(line).toBeDefined()
    expect(line!.html()).not.toMatch(/red-|result-loss/)
  })
})

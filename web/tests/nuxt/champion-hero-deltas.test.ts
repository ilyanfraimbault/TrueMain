import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import { ChampionHero, UApp } from '#components'
import type { ChampionTrendPoint } from '#shared/contract/api'

/**
 * The banner's moves against the previous patch: one that prints as `0.0 pts`
 * is hidden rather than drawn with an arrow (#2724).
 */

const trend: ChampionTrendPoint[] = [
  { patch: '16.21', winRate: 0.5, pickRate: 0.05, banRate: 0.1, games: 1200 },
  // Win rate +2.0 pts, pick rate +0.04 pts (rounds to zero), ban rate −1.0 pt.
  { patch: '16.22', winRate: 0.52, pickRate: 0.0504, banRate: 0.09, games: 1350 },
]

describe('ChampionHero moves', () => {
  it('hides a move that rounds to zero and keeps the others', async () => {
    const props = {
      championName: 'Ahri',
      championIconUrl: null,
      championId: 103,
      splashUrl: null,
      position: 'MIDDLE',
      patch: '16.22',
      totalGames: 1350,
      trend,
    }
    // The banner's tooltips need the app's tooltip provider.
    const wrapper = await mountSuspended(
      defineComponent({ setup: () => () => h(UApp, null, () => h(ChampionHero, props)) }),
      { global: { stubs: { KpiTile: true } } },
    )

    const tiles = wrapper.findAllComponents({ name: 'KpiTile' })
    const deltas = Object.fromEntries(tiles.map(tile => [tile.props('label'), tile.props('delta')]))
    expect(deltas['Win rate']).toMatchObject({ text: '+2.0 pts', direction: 'up' })
    expect(deltas['Pick rate']).toBeNull()
    expect(deltas['Ban rate']).toMatchObject({ text: '−1.0 pts', direction: 'down' })
  })
})

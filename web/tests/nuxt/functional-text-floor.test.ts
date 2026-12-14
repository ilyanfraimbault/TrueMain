import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import { ChampionHero, LeaderboardRowPlace, LeaderboardScore, ProfileDedicationCard, UApp } from '#components'
import type { DedicationReadModel } from '#shared/contract/api'

/**
 * Functional text has an 11 px floor, the theme's `text-2xs` (#2758): labels
 * take it, a line read as text takes `text-xs`, and only a place too long for
 * its fixed slot steps under it, on a narrow row.
 */

const dedication: DedicationReadModel = {
  score: 50.7,
  championId: 64,
  isOtp: false,
  playRate: 0.3,
  championGames: 15,
  recentGames: 50,
  masteryPoints: 1_400_000,
  masteryRank: 1,
  daysSinceLastPlayed: 2,
  parts: [
    { key: 'playRate', points: 11.25, maxPoints: 55 },
    { key: 'mastery', points: 24.416, maxPoints: 30 },
    { key: 'masteryRank', points: 15, maxPoints: 15 },
  ],
}

describe('the leaderboard place', () => {
  it('sets four and five digits at the floor, and only six or more under it on a narrow row', async () => {
    const four = await mountSuspended(LeaderboardRowPlace, { props: { rank: 1234 } })
    expect(four.classes()).toEqual(expect.arrayContaining(['w-9', 'text-2xs']))

    const five = await mountSuspended(LeaderboardRowPlace, { props: { rank: 7, maxRank: 12_345 } })
    expect(five.classes()).toEqual(expect.arrayContaining(['w-10', 'text-2xs']))

    const six = await mountSuspended(LeaderboardRowPlace, { props: { rank: 7, maxRank: 123_456 } })
    expect(six.classes()).toEqual(expect.arrayContaining(['text-[8px]', '@xl:text-2xs']))
  })
})

describe('the Truemain score', () => {
  it('labels the card at the floor and prints its last-played line as text', async () => {
    const wrapper = await mountSuspended(ProfileDedicationCard, { props: { dedication, champions: [], nameTag: 'Player-EUW' } })

    const caption = wrapper.findAll('span').find(span => span.text() === 'out of 100')
    expect(caption?.classes()).toContain('text-2xs')
    const lastPlayed = wrapper.findAll('p').find(p => p.text().includes('2 days'))
    expect(lastPlayed?.classes()).toContain('text-xs')
  })

  it('prints the last-played line as text in the leaderboard tooltip too', async () => {
    const wrapper = await mountSuspended(LeaderboardScore, {
      props: { dedication, championName: 'Kindred' },
      global: { stubs: { UTooltip: { template: '<div><slot /><slot name="content" /></div>' } } },
    })

    const lastPlayed = wrapper.findAll('p').find(p => p.text().includes('2 days'))
    expect(lastPlayed?.classes()).toContain('text-xs')
  })
})

describe('the champion banner', () => {
  it('captions the tier at the floor', async () => {
    const props = { championName: 'Ahri', championIconUrl: null, championId: 103, splashUrl: null, position: 'MIDDLE', patch: '16.22', totalGames: 1350, tier: 'S' }
    const wrapper = await mountSuspended(
      defineComponent({ setup: () => () => h(UApp, null, () => h(ChampionHero, props)) }),
      { global: { stubs: { KpiTile: true } } },
    )

    const caption = wrapper.findAll('span').find(span => span.text() === 'Tier')
    expect(caption?.classes()).toContain('text-2xs')
  })
})

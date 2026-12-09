import { describe, expect, it } from 'vitest'
import { tierlistTeaserRowLabel, truemainsTeaserRowLabel } from '~/utils/home-teasers'

// The homepage teaser rows are links whose column heads are hidden from
// assistive tech: the label is the only place the column names exist (#2729).
describe('tierlistTeaserRowLabel', () => {
  it('reads the line as one sentence with its column names', () => {
    expect(tierlistTeaserRowLabel({ place: 1, name: 'Lee Sin', lane: 'Jungle', tier: 'S', winRate: 0.523, pickRate: 0.061 }))
      .toBe('1. Lee Sin, Jungle, tier S, win rate 52%, pick rate 6%')
  })

  it('drops a lane it cannot name', () => {
    expect(tierlistTeaserRowLabel({ place: 3, name: 'Ahri', lane: undefined, tier: 'A', winRate: 0.5, pickRate: 0.1 }))
      .toBe('3. Ahri, tier A, win rate 50%, pick rate 10%')
  })
})

describe('truemainsTeaserRowLabel', () => {
  it('writes the full rank the crest only shows on hover', () => {
    expect(truemainsTeaserRowLabel({
      place: 1,
      riotId: 'Player#EUW',
      main: 'Ahri',
      ranked: { tier: 'CHALLENGER', division: 'I', leaguePoints: 1204 },
      wins: 120,
      losses: 98,
      winRate: 0.55,
    })).toBe('1. Player#EUW, main Ahri, Challenger · 1,204 LP, 120 wins 98 losses, win rate 55%')
  })

  it('keeps the division below the apex and says unranked without a rank', () => {
    expect(truemainsTeaserRowLabel({
      place: 2,
      riotId: 'Other#NA1',
      main: null,
      ranked: { tier: 'DIAMOND', division: 'II', leaguePoints: 42 },
      wins: null,
      losses: null,
      winRate: null,
    })).toBe('2. Other#NA1, Diamond II · 42 LP')
    expect(truemainsTeaserRowLabel({ place: 3, riotId: 'X#1', main: 'Zed', ranked: null, wins: 1, losses: 2, winRate: 0.33 }))
      .toBe('3. X#1, main Zed, unranked, 1 wins 2 losses, win rate 33%')
  })
})

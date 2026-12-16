import { describe, expect, it } from 'vitest'
import { championLines, laneLines, mainLane } from '~/utils/player-form'
import { game } from './fixtures'

describe('championLines', () => {
  const games = [
    game({ gameId: 1, championId: 7, position: 'MIDDLE', win: true, kills: 10, deaths: 2, assists: 4 }),
    game({ gameId: 2, championId: 7, position: 'TOP', win: false, kills: 1, deaths: 6, assists: 3 }),
    game({ gameId: 3, championId: 7, position: 'MIDDLE', win: true, kills: 4, deaths: 1, assists: 8 }),
    game({ gameId: 4, championId: 3, position: null, win: true, kills: 2, deaths: 2, assists: 2, queueId: 450 }),
    game({ gameId: 5, championId: 7, position: 'TOP', win: false, remake: true }),
    game({ gameId: 6, championId: 9, position: 'JUNGLE', win: false, remake: true }),
  ]

  it('counts games, wins and the KDA line per champion, remakes aside, most played first', () => {
    expect(championLines(games)).toEqual([
      { championId: 7, position: 'MIDDLE', games: 3, wins: 2, kills: 15, deaths: 9, assists: 15 },
      { championId: 3, position: null, games: 1, wins: 1, kills: 2, deaths: 2, assists: 2 },
    ])
  })

  it('orders champions on as many games by wins', () => {
    const lines = championLines([
      game({ gameId: 1, championId: 1, win: false }),
      game({ gameId: 2, championId: 2, win: true }),
    ])
    expect(lines.map(line => line.championId)).toEqual([2, 1])
  })
})

describe('laneLines', () => {
  it('counts games and wins on every lane, in lane order, unplayed lanes at zero', () => {
    const games = [
      game({ gameId: 1, position: 'MIDDLE', win: true }),
      game({ gameId: 2, position: 'MIDDLE', win: false }),
      game({ gameId: 3, position: 'UTILITY', win: true }),
      game({ gameId: 4, position: 'TOP', win: true, remake: true }),
      game({ gameId: 5, position: null, win: true, queueId: 450 }),
    ]
    expect(laneLines(games)).toEqual([
      { position: 'TOP', games: 0, wins: 0 },
      { position: 'JUNGLE', games: 0, wins: 0 },
      { position: 'MIDDLE', games: 2, wins: 1 },
      { position: 'BOTTOM', games: 0, wins: 0 },
      { position: 'UTILITY', games: 1, wins: 1 },
    ])
  })
})

describe('mainLane', () => {
  it('is the lane with the most counted games, the earlier lane on a tie', () => {
    expect(mainLane([
      game({ gameId: 1, position: 'UTILITY' }),
      game({ gameId: 2, position: 'MIDDLE' }),
      game({ gameId: 3, position: 'UTILITY' }),
      game({ gameId: 4, position: 'MIDDLE' }),
      game({ gameId: 5, position: 'TOP', remake: true }),
    ])).toBe('MIDDLE')
  })

  it('is null with no game on a lane', () => {
    expect(mainLane([game({ gameId: 1, position: null, queueId: 450 })])).toBeNull()
    expect(mainLane([])).toBeNull()
  })
})

import { describe, expect, it } from 'vitest'
import type { BoardSeat } from '~/utils/game-board'
import { gameRows, loadingRows, shownRow } from '~/utils/game-board'
import { formBasis, matchupGroups } from '~/utils/lane-matchup'
import { sampleGame } from '~/utils/overlay-sample'
import { FAILED, form, hidden, known, laning, ok } from './loading-fixtures'

const seat = (line: BoardSeat['line']): BoardSeat =>
  ({ line, live: null, championId: line?.championId ?? null, riotId: 'Me#EUW', position: 'MIDDLE', isMe: false })

describe('loadingRows', () => {
  it('pairs the players lane against lane, our side on the left', () => {
    const rows = loadingRows([
      known({ team: 'ORDER', position: 'MIDDLE', championId: 61 }),
      known({ team: 'CHAOS', position: 'MIDDLE', isMe: true }),
      known({ team: 'CHAOS', position: 'TOP', championId: 266 }),
      known({ team: 'ORDER', position: 'TOP', championId: 54 }),
    ])
    expect(rows.map(row => [row.lane, row.ally?.championId, row.enemy?.championId])).toEqual([['TOP', 266, 54], ['MIDDLE', 103, 61]])
  })

  it('names no lane in a queue without roles, nor for a player alone on theirs', () => {
    expect(loadingRows([known({ position: '' }), hidden({ position: '' })])[0]!.lane).toBeNull()
    expect(loadingRows([known()])[0]).toMatchObject({ lane: null, enemy: null })
  })
})

describe('gameRows', () => {
  it('puts each player beside their loading line, and keeps the board without any', () => {
    const game = sampleGame()
    const me = game.players.find(player => player.isMe)!
    const line = known({ riotId: '', team: me.team, championId: 103, isMe: true })
    const rows = gameRows(game, [line], alias => (alias === me.champion ? 103 : null))
    const ours = rows.flatMap(row => [row.ally, row.enemy]).find(player => player?.isMe)
    expect(ours).toMatchObject({ line, live: me, championId: 103 })

    const bare = gameRows(game, [], () => null)
    expect(bare).toHaveLength(5)
    expect(bare.map(row => row.lane)).toEqual(['TOP', 'JUNGLE', 'MIDDLE', 'BOTTOM', 'UTILITY'])
    expect(shownRow(bare, null)).toBeNull()
  })
})

describe('shownRow', () => {
  const players = [
    known({ position: 'TOP' }), hidden({ position: 'TOP' }),
    known({ position: 'MIDDLE', isMe: true }), hidden({ position: 'MIDDLE' }),
    known({ position: 'BOTTOM' }),
  ]
  const rows = loadingRows(players)

  it('is our lane, or the pointed one while it is pointed at', () => {
    expect(shownRow(rows, null)?.lane).toBe('MIDDLE')
    expect(shownRow(rows, rows[0]!.key)?.lane).toBe('TOP')
  })

  it('stays on our lane over a row with nobody to face', () => {
    expect(shownRow(rows, rows[2]!.key)?.lane).toBe('MIDDLE')
  })

  it('is the first lane when none is ours', () => {
    expect(shownRow(loadingRows(players.map(player => ({ ...player, isMe: false }))), null)?.lane).toBe('TOP')
  })
})

describe('matchupGroups', () => {
  const played = known({ form: ok(form({ championGames: 14, championWins: 9, championKills: 84, championDeaths: 56, championAssists: 98 })), laning: ok(laning(10, 7, 640)) })
  const line = (groups: ReturnType<typeof matchupGroups>, label: string) => groups.flatMap(group => group.lines).find(entry => entry.label === label)!

  it('prints both sides and dims the one behind', () => {
    const groups = matchupGroups(seat(played), seat(known({ form: ok(form({ championGames: 2 })), laning: ok(laning(2, 0, -900)) })))
    expect(line(groups, 'Win rate')).toMatchObject({ ally: { text: '64%', behind: false }, enemy: { text: '0%', behind: true } })
    expect(line(groups, 'KDA').ally.text).toBe('3.25')
    expect(line(groups, 'Gold')).toMatchObject({ ally: { text: '+640', fill: 0.64 }, enemy: { text: '−900', fill: 0, behind: true } })
  })

  it('prints nothing for what was not read, and calls no one behind against it', () => {
    for (const other of [hidden(), known({ form: FAILED, laning: FAILED })]) {
      const rate = line(matchupGroups(seat(played), seat(other)), 'Win rate')
      expect(rate.enemy).toEqual({ text: null, fill: 0, behind: false, pending: false })
      expect(rate.ally.behind).toBe(false)
    }
    expect(line(matchupGroups(seat(played), seat(known())), 'Gold').enemy.pending).toBe(true)
  })

  it('has no win rate for a first time on the champion', () => {
    const groups = matchupGroups(seat(played), seat(known({ form: ok(form()), laning: ok(laning(0, 0)) })))
    expect(line(groups, 'Win rate').enemy.text).toBeNull()
    expect(line(groups, 'Games').enemy.text).toBe('0')
  })
})

describe('formBasis', () => {
  it('says what a player\'s part rests on', () => {
    const basis = (line: BoardSeat['line']) => formBasis(seat(line), 'Me', 'Ahri')
    expect(basis(known({ laning: ok(laning(10, 7)) }))).toBe('Me, 7W 3L on Ahri')
    expect(basis(known({ laning: ok(laning(0, 0)) }))).toBe('Me, first time on Ahri')
    expect(basis(known({ laning: FAILED }))).toBe('Me, no history')
    expect(basis(known())).toBe('Me, still reading')
    expect(basis(hidden())).toBe('Anonymous player')
  })
})

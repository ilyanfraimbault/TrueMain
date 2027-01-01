import { describe, expect, it } from 'vitest'
import type { Moment } from '#common/utils/recording-moments'
import type { RecapTurningPoint } from '#common/utils/recording-curve'
import { eventDuel, eventLabel, timelineRows } from '#common/utils/recording-events'
import { momentCast } from '#common/utils/recording-moments'

const moment = (kind: Moment['kind'], videoMs: number, extra: Partial<Moment> = {}): Moment =>
  ({ kind, videoMs, endVideoMs: videoMs, kills: kind === 'kill' ? 1 : 0, ally: null, killerId: null, victimIds: [], dragon: null, ...extra })

const swing = (icon: Moment['kind'], videoMs: number, ours: boolean, extra: Partial<RecapTurningPoint> = {}): RecapTurningPoint =>
  ({ label: `${icon} swing`, ours, delta: ours ? 0.1 : -0.1, gold: null, gameMs: videoMs, videoMs, icon, killerId: null, victimId: null, ...extra })

const kinds = (events: ReturnType<typeof timelineRows>['own']) => events.map(event => event.moment?.kind ?? event.swing!.label)

describe('timelineRows', () => {
  it('keeps the player\'s events on their row and the objectives on the game\'s', () => {
    const { own, game } = timelineRows([
      moment('kill', 1_000),
      moment('grubs', 2_000, { ally: true }),
      moment('death', 3_000),
      moment('tower', 4_000, { ally: false }),
      moment('assist', 5_000),
      moment('marked', 6_000),
    ], [])
    expect(kinds(own)).toEqual(['kill', 'death', 'assist', 'marked'])
    expect(kinds(game)).toEqual(['grubs', 'tower'])
    expect(game.map(event => event.side)).toEqual(['ally', 'enemy'])
  })

  it('puts a turning point between other players on the game\'s row, in order', () => {
    const { own, game } = timelineRows([moment('baron', 9_000, { ally: true })], [swing('kill', 4_000, false, { killerId: 7, victimId: 2 })])
    expect(own).toEqual([])
    expect(kinds(game)).toEqual(['kill swing', 'baron'])
    expect(game[0]).toMatchObject({ side: 'enemy', moment: null })
  })

  it('merges an objective with its turning point, not with the other side\'s', () => {
    const { game } = timelineRows([moment('dragon', 5_000, { ally: true })], [swing('dragon', 5_000, true), swing('tower', 5_000, true), swing('dragon', 5_000, false)])
    expect(game).toHaveLength(3)
    expect(game.find(event => event.moment)?.swing).toMatchObject({ icon: 'dragon', ours: true })
  })

  it('leaves the turning points the player took part in on their row', () => {
    const moments = [
      moment('kill', 1_000, { victimIds: [6] }),
      moment('assist', 20_000, { killerId: 2, victimIds: [7] }),
      moment('death', 40_000, { killerId: 8 }),
    ]
    const { own, game } = timelineRows(moments, [
      swing('kill', 1_000, true, { killerId: 3, victimId: 6 }),
      swing('kill', 20_000, true, { killerId: 2, victimId: 7 }),
      swing('kill', 40_000, false, { killerId: 8, victimId: 3 }),
    ])
    expect(game).toEqual([])
    expect(own.map(event => event.swing?.delta)).toEqual([0.1, 0.1, -0.1])
  })

  it('tells a teammate\'s kill from the player\'s at the same instant', () => {
    const { own, game } = timelineRows(
      [moment('kill', 1_000, { victimIds: [6] }), moment('death', 1_000, { killerId: 8 })],
      [swing('kill', 1_000, true, { killerId: 2, victimId: 9 }), swing('kill', 1_000, false, { killerId: 7, victimId: 2 })],
    )
    expect(own.every(event => event.swing === null)).toBe(true)
    expect(game).toHaveLength(2)
  })

  it('takes a multi-kill\'s turning points off the curve without giving it one kill\'s points', () => {
    const { own, game } = timelineRows(
      [moment('kill', 1_000, { kills: 3, endVideoMs: 9_000, victimIds: [6, 7, 8] })],
      [swing('kill', 9_000, true, { victimId: 8 }), swing('kill', 1_000, true, { victimId: 6 })],
    )
    expect(game).toEqual([])
    expect(own[0]!.swing).toBeNull()
  })

  it('matches the moments of an older build, which name nobody, by instant and side', () => {
    const { game } = timelineRows([moment('kill', 1_000), moment('death', 5_000)], [
      swing('kill', 1_000, true, { victimId: 6 }),
      swing('kill', 5_000, false, { killerId: 7 }),
      swing('kill', 5_000, true, { victimId: 9 }),
    ])
    expect(game).toHaveLength(1)
    expect(game[0]!.side).toBe('ally')
  })
})

describe('an event in words', () => {
  const cast = momentCast(103, { champions: [{ participantId: 2, championId: 64 }, { participantId: 7, championId: 254 }] })

  it('names a turning point\'s two players, and none for an objective', () => {
    const { game } = timelineRows([], [swing('kill', 1_000, false, { killerId: 7, victimId: 2 }), swing('tower', 2_000, true)])
    expect(eventDuel(game[0]!, cast)).toEqual({ killer: 254, victims: [64] })
    expect(eventDuel(game[1]!, cast)).toBeNull()
    expect(eventLabel(game[1]!)).toBe('tower swing')
  })
})

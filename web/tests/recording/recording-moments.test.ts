import type { Moment } from '#common/utils/recording-moments'
import { describe, expect, it } from 'vitest'
import { momentCast, momentDuel, momentLabel, momentIconUrl, momentTone, proposeClipTitle } from '#common/utils/recording-moments'

const moment = (kind: Moment['kind'], extra: Partial<Moment> = {}): Moment =>
  ({ kind, videoMs: 0, endVideoMs: 0, kills: kind === 'kill' ? 1 : 0, ally: null, killerId: null, victimIds: [], dragon: null, ...extra })

// The player plays Ahri (103) as participant 3; Zed (238) is 7, Lux (99) is 8, Thresh (412) is 4.
const cast = momentCast(103, { champions: [
  { participantId: 3, championId: 103 },
  { participantId: 4, championId: 412 },
  { participantId: 7, championId: 238 },
  { participantId: 8, championId: 99 },
] })

describe('a moment in champions', () => {
  it('names the player the killer of their kills, every victim after', () => {
    expect(momentDuel(moment('kill', { kills: 2, victimIds: [7, 8] }), cast)).toEqual({ killer: 103, victims: [238, 99] })
  })

  it('names the player the victim of their deaths', () => {
    expect(momentDuel(moment('death', { killerId: 7 }), cast)).toEqual({ killer: 238, victims: [103] })
    // An execution: no champion landed it.
    expect(momentDuel(moment('death'), cast)).toEqual({ killer: null, victims: [103] })
  })

  it('names the ally who landed an assisted kill', () => {
    expect(momentDuel(moment('assist', { killerId: 4, victimIds: [7] }), cast)).toEqual({ killer: 412, victims: [238] })
  })

  it('names no one without a scoreboard or for an objective', () => {
    const bare = momentCast(null, null)
    expect(momentDuel(moment('assist', { killerId: 4, victimIds: [7] }), bare)).toBeNull()
    expect(momentDuel(moment('kill', { victimIds: [7] }), momentCast(103, null))).toEqual({ killer: 103, victims: [] })
    expect(momentDuel(moment('baron', { ally: true }), cast)).toBeNull()
  })
})

describe('an objective', () => {
  it('reads its drake\'s element when it was kept', () => {
    expect(momentLabel(moment('dragon', { ally: true, dragon: 'infernal' }))).toBe('Infernal Drake')
    expect(momentLabel(moment('dragon', { ally: false, dragon: 'ocean' }))).toBe('Enemy Ocean Drake')
    expect(momentLabel(moment('dragon', { ally: true }))).toBe('Dragon')
  })

  it('is drawn with the game\'s minimap icon of it', () => {
    expect(momentIconUrl(moment('dragon', { dragon: 'chemtech' }))).toMatch(/\/dragon_chemtech\.png$/)
    expect(momentIconUrl(moment('dragon'))).toMatch(/\/dragon\.png$/)
    expect(momentIconUrl(moment('herald'))).toMatch(/\/riftherald\.png$/)
    expect(momentIconUrl(moment('kill'))).toBeNull()
    expect(momentIconUrl(moment('marked'))).toBeNull()
    expect(momentDuel(moment('marked'), cast)).toBeNull()
  })
})

describe('a moment\'s tone', () => {
  it('colours the player\'s own moments by what they did', () => {
    expect(momentTone(moment('kill'))).toBe('text-data-good')
    expect(momentTone(moment('death'))).toBe('text-red-400')
    expect(momentTone(moment('assist'))).toBe('text-ink-300')
    expect(momentTone(moment('marked'))).toBe('text-primary')
  })

  it('colours an objective by the side that took it', () => {
    expect(momentTone(moment('baron', { ally: true }))).toBe('text-ally')
    expect(momentTone(moment('baron', { ally: false }))).toBe('text-enemy')
  })
})

describe('a clip\'s proposed title', () => {
  const at = (kind: Moment['kind'], videoMs: number, extra: Partial<Moment> = {}) => moment(kind, { videoMs, endVideoMs: videoMs, ...extra })
  const title = (moments: Moment[], champion: string | null = 'Ahri') => proposeClipTitle(moments, 10_000, 40_000, champion)

  it('names one kill run by its size, on the champion', () => {
    expect(title([at('kill', 20_000)])).toBe('Kill on Ahri')
    expect(title([at('kill', 20_000, { kills: 5 })])).toBe('Pentakill on Ahri')
    expect(title([at('kill', 20_000, { kills: 2 })], null)).toBe('Double kill')
  })

  it('counts several kill runs, unless one is a triple or more', () => {
    expect(title([at('kill', 20_000), at('kill', 30_000, { kills: 2 })])).toBe('3 kills on Ahri')
    expect(title([at('kill', 20_000), at('kill', 30_000, { kills: 3 })])).toBe('Triple kill on Ahri')
  })

  it('joins the kills to the most telling objective the team took', () => {
    expect(title([at('kill', 20_000), at('dragon', 25_000, { ally: true }), at('baron', 30_000, { ally: true })])).toBe('Kill + Baron')
    expect(title([at('herald', 25_000, { ally: true }), at('tower', 30_000, { ally: true })])).toBe('Rift Herald')
  })

  it('ignores what happens outside the range', () => {
    expect(title([at('kill', 5_000), at('baron', 45_000, { ally: true })])).toBe('Ahri at 0:10')
  })

  it('falls back on assists, a death, an objective lost, then a mark', () => {
    expect(title([at('assist', 20_000)])).toBe('Assist')
    expect(title([at('assist', 20_000), at('assist', 30_000)])).toBe('2 assists')
    expect(title([at('death', 20_000)])).toBe('Death')
    expect(title([at('baron', 20_000, { ally: false })])).toBe('Enemy Baron')
    expect(title([at('marked', 20_000)])).toBe('Marked moment')
  })

  it('names an empty range after its place in the game', () => {
    expect(title([])).toBe('Ahri at 0:10')
    expect(title([], null)).toBe('Clip at 0:10')
  })
})

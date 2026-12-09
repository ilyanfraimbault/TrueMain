import { describe, expect, it } from 'vitest'
import {
  goldDiffBand,
  laneVerdict,
  LANE_DOMINANT_GOLD,
  LANE_EVEN_GOLD,
  LANE_VERDICT_MIN_GAMES,
} from '#common/utils/lane-verdict'

const SAMPLE = LANE_VERDICT_MIN_GAMES

describe('laneVerdict', () => {
  it('bands the gold gap into the five verdicts', () => {
    expect(laneVerdict(600, SAMPLE)?.label).toBe('Very good lane')
    expect(laneVerdict(200, SAMPLE)?.label).toBe('Good lane')
    expect(laneVerdict(40, SAMPLE)?.label).toBe('Even lane')
    expect(laneVerdict(-200, SAMPLE)?.label).toBe('Bad lane')
    expect(laneVerdict(-600, SAMPLE)?.label).toBe('Hard lane')
  })

  it('colours on the one-sided data axis: rose gold for an edge, neutral otherwise', () => {
    // A measurement takes no second hue (#1096, #2730): a losing lane is not
    // flagged in amber or red, it is merely not highlighted. The variant, not
    // the colour, carries how decided the call is.
    const tone = (gap: number) => {
      const v = laneVerdict(gap, SAMPLE)
      return v && [v.color, v.variant]
    }
    expect(tone(600)).toEqual(['primary', 'subtle'])
    expect(tone(200)).toEqual(['primary', 'soft'])
    expect(tone(40)).toEqual(['neutral', 'soft'])
    expect(tone(-200)).toEqual(['neutral', 'soft'])
    expect(tone(-600)).toEqual(['neutral', 'subtle'])
  })

  it('puts each boundary in the stronger band, symmetrically', () => {
    // The edges are the whole contract of a banding function: 150 must not read
    // as even on one side and good on the other.
    expect(laneVerdict(LANE_EVEN_GOLD, SAMPLE)?.label).toBe('Good lane')
    expect(laneVerdict(LANE_EVEN_GOLD - 1, SAMPLE)?.label).toBe('Even lane')
    expect(laneVerdict(-LANE_EVEN_GOLD, SAMPLE)?.label).toBe('Bad lane')
    expect(laneVerdict(-(LANE_EVEN_GOLD - 1), SAMPLE)?.label).toBe('Even lane')
    expect(laneVerdict(LANE_DOMINANT_GOLD, SAMPLE)?.label).toBe('Very good lane')
    expect(laneVerdict(LANE_DOMINANT_GOLD - 1, SAMPLE)?.label).toBe('Good lane')
    expect(laneVerdict(-LANE_DOMINANT_GOLD, SAMPLE)?.label).toBe('Hard lane')
  })

  it('withholds a verdict when there is nothing to call', () => {
    // An unmeasured gap and a gap measured on three lanes are both "we do not
    // know" — neither may become "Even lane", the most confident-looking answer.
    expect(laneVerdict(null, 500)).toBeNull()
    expect(laneVerdict(0, SAMPLE - 1)).toBeNull()
    expect(laneVerdict(900, 3)).toBeNull()
    expect(laneVerdict(0, SAMPLE)?.label).toBe('Even lane')
  })

  it('says matchup, not lane, where there is no lane', () => {
    expect(laneVerdict(600, SAMPLE, 'matchup')?.label).toBe('Very good matchup')
    expect(laneVerdict(0, SAMPLE, 'matchup')?.label).toBe('Even matchup')
  })
})

describe('goldDiffBand', () => {
  it('reads the same bands as the tone, on the same boundaries', () => {
    expect(goldDiffBand(LANE_EVEN_GOLD)).toBe('good')
    expect(goldDiffBand(LANE_EVEN_GOLD - 1)).toBe('mid')
    expect(goldDiffBand(-(LANE_EVEN_GOLD - 1))).toBe('mid')
    expect(goldDiffBand(-LANE_EVEN_GOLD)).toBe('bad')
  })

  it('separates a measured draw from a gap nobody measured', () => {
    // `mid` is "we measured it and it is even"; `default` is "there is no such
    // reading". Collapsing them prints the most decisive-looking verdict there
    // is — dead even — out of data that does not exist (#976).
    expect(goldDiffBand(0)).toBe('mid')
    expect(goldDiffBand(null)).toBe('default')
    expect(goldDiffBand(undefined)).toBe('default')
  })
})

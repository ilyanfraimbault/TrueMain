import { describe, expect, it } from 'vitest'
import {
  BAN_RATE_HIGH,
  BAN_RATE_NOTABLE,
  banRateTone,
  PICK_RATE_HIGH,
  PICK_RATE_NOTABLE,
  pickRateTone,
  printedPercent,
  shrunkWinRateTone,
  VARIATION_SHARE_DOMINANT,
  VARIATION_SHARE_LEADING,
  VARIATION_SHARE_NICHE,
  variationShareTone,
  WIN_RATE_DECISIVE,
  WIN_RATE_EDGE,
  winRateBand,
  winRateTone,
} from '#common/utils/rate-tone'

describe('winRateTone', () => {
  it('bands the gap from 50% into the data-axis colours, one step below average', () => {
    expect(winRateTone(0.56)).toBe('text-data-good')
    expect(winRateTone(0.52)).toBe('text-data-good-dim')
    expect(winRateTone(0.5)).toBe('text-data-mid')
    expect(winRateTone(0.48)).toBe('text-dimmed')
    expect(winRateTone(0.44)).toBe('text-dimmed')
  })

  it('puts each boundary in the stronger band, symmetrically', () => {
    // The edges are the whole contract of a banding function: 51% must not read
    // as noise on one side while 49% reads as a deficit on the other.
    expect(winRateTone(0.5 + WIN_RATE_EDGE)).toBe('text-data-good-dim')
    expect(winRateTone(0.5 - WIN_RATE_EDGE)).toBe('text-dimmed')
    expect(winRateTone(0.5 + WIN_RATE_DECISIVE)).toBe('text-data-good')
    expect(winRateTone(0.5 - WIN_RATE_DECISIVE)).toBe('text-dimmed')
  })

  it('stays muted when there is no win rate to colour', () => {
    expect(winRateTone(null)).toBe('text-muted')
    expect(winRateTone(undefined)).toBe('text-muted')
  })

  it('tones the printed percent, not the raw ratio (#2724)', () => {
    // Both print "50%": neither is coloured.
    expect(winRateTone(0.5049)).toBe('text-data-mid')
    expect(winRateTone(0.4951)).toBe('text-data-mid')
    // Both print "53%": one tint, the decisive one.
    expect(winRateTone(0.5251)).toBe('text-data-good')
    expect(winRateTone(0.5349)).toBe('text-data-good')
    // Both print "51%" / "49%".
    expect(winRateTone(0.5051)).toBe('text-data-good-dim')
    expect(winRateTone(0.4949)).toBe('text-dimmed')
  })

  it('follows the caller\'s precision when it prints decimals', () => {
    // "50.5%" is half a point off: noise at one decimal.
    expect(winRateTone(0.5049, 1)).toBe('text-data-mid')
    // "51.0%" at one decimal, "51%" at none.
    expect(winRateTone(0.50951, 1)).toBe('text-data-good-dim')
    expect(winRateTone(0.50949, 1)).toBe('text-data-mid')
    expect(winRateBand(0.50949, 1)).toBe('mid')
  })
})

describe('shrunkWinRateTone', () => {
  it('lets the shrunk rate set the loudness on the printed side', () => {
    // Printed "56%", shrunk to 52%: ahead, but not decisively.
    expect(shrunkWinRateTone(0.56, 0.52)).toBe('text-data-good-dim')
    expect(shrunkWinRateTone(0.56, 0.555)).toBe('text-data-good')
    expect(shrunkWinRateTone(0.44, 0.47)).toBe('text-dimmed')
  })

  it('never colours a figure printed as the average, nor flips its side', () => {
    // Printed "50%", shrunk toward a field rate above 50%.
    expect(shrunkWinRateTone(0.4951, 0.512)).toBe('text-data-mid')
    // Printed "52%", shrunk under 49%.
    expect(shrunkWinRateTone(0.52, 0.488)).toBe('text-data-mid')
  })

  it('stays muted with no figure to print', () => {
    expect(shrunkWinRateTone(null, 0.52)).toBe('text-muted')
    expect(shrunkWinRateTone(0.52, null)).toBe('text-data-mid')
  })
})

describe('printedPercent', () => {
  it('reads the figure formatPercentage prints', () => {
    expect(printedPercent(0.5349)).toBe(53)
    expect(printedPercent(0.5351)).toBe(54)
    expect(printedPercent(0.53449, 1)).toBe(53.4)
    expect(printedPercent(0)).toBe(0)
  })
})

describe('presence tones on the printed percent', () => {
  it('colours a rate printed at the threshold', () => {
    // 1.94% prints "2%" (the notable edge) at a whole percent, "1.9%" at one decimal.
    expect(pickRateTone(0.0194)).toBe('text-data-good-dim')
    expect(pickRateTone(0.0194, 1)).toBe('text-muted')
    expect(banRateTone(0.1494)).toBe('text-data-good')
    expect(banRateTone(0.1494, 1)).toBe('text-data-good-dim')
  })
})

describe('pickRateTone', () => {
  it('only colours the high end — a rare pick is not a bad one', () => {
    expect(pickRateTone(0.06)).toBe('text-data-good')
    expect(pickRateTone(0.03)).toBe('text-data-good-dim')
    expect(pickRateTone(0.003)).toBe('text-muted')
    expect(pickRateTone(0)).toBe('text-muted')
  })

  it('puts each boundary in the stronger band', () => {
    expect(pickRateTone(PICK_RATE_HIGH)).toBe('text-data-good')
    expect(pickRateTone(PICK_RATE_NOTABLE)).toBe('text-data-good-dim')
    expect(pickRateTone(PICK_RATE_NOTABLE - 0.006)).toBe('text-muted')
  })
})

describe('banRateTone', () => {
  it('runs an order of magnitude above pick rate, so it bands higher', () => {
    expect(banRateTone(0.3)).toBe('text-data-good')
    expect(banRateTone(0.09)).toBe('text-data-good-dim')
    expect(banRateTone(0.02)).toBe('text-muted')
    // The scales are genuinely different: 6% is a busy ban and an unheard-of pick.
    expect(banRateTone(0.06)).toBe('text-data-good-dim')
    expect(pickRateTone(0.06)).toBe('text-data-good')
  })

  it('puts each boundary in the stronger band', () => {
    expect(banRateTone(BAN_RATE_HIGH)).toBe('text-data-good')
    expect(banRateTone(BAN_RATE_NOTABLE)).toBe('text-data-good-dim')
    expect(banRateTone(BAN_RATE_NOTABLE - 0.006)).toBe('text-muted')
  })

  it('stays muted for a patch that never observed bans (#920)', () => {
    expect(banRateTone(null)).toBe('text-muted')
  })
})

describe('winRateBand', () => {
  it('collapses the dim step but keeps the side', () => {
    expect(winRateBand(0.5 + WIN_RATE_DECISIVE)).toBe('good')
    expect(winRateBand(0.5 + WIN_RATE_EDGE)).toBe('good')
    expect(winRateBand(0.5 - WIN_RATE_EDGE)).toBe('bad')
    expect(winRateBand(0.5 - WIN_RATE_DECISIVE)).toBe('bad')
  })

  it('separates a measured average from no reading at all', () => {
    // `mid` is "measured, and it is 50%"; `default` is "there is nothing to
    // read" — the em-dash case. `StatBlock` colours the two differently.
    expect(winRateBand(0.5)).toBe('mid')
    expect(winRateBand(null)).toBe('default')
    expect(winRateBand(undefined)).toBe('default')
  })
})

describe('variationShareTone', () => {
  it('rests on plain text and moves off it in both directions', () => {
    // The reading a build card's chips must produce: a majority takes the
    // accent, the field around it is plain, and the tail fades out.
    expect(variationShareTone(0.68)).toBe('text-data-good')
    expect(variationShareTone(0.51)).toBe('text-data-good-dim')
    expect(variationShareTone(0.33)).toBe('text-default')
    expect(variationShareTone(0.13)).toBe('text-muted')
  })

  it('puts each boundary in the stronger band', () => {
    expect(variationShareTone(VARIATION_SHARE_DOMINANT)).toBe('text-data-good')
    expect(variationShareTone(VARIATION_SHARE_LEADING)).toBe('text-data-good-dim')
    expect(variationShareTone(VARIATION_SHARE_NICHE)).toBe('text-default')
    expect(variationShareTone(VARIATION_SHARE_NICHE - 0.001)).toBe('text-muted')
  })

  it('does not share the tier list\'s scale', () => {
    // The defect this scale exists for: on `pickRateTone`'s bands every chip a
    // variation card can render — the floor is 10% — is the full accent.
    expect(pickRateTone(0.13)).toBe('text-data-good')
    expect(variationShareTone(0.13)).toBe('text-muted')
  })

  it('stays muted when there is no share to colour', () => {
    expect(variationShareTone(null)).toBe('text-muted')
    expect(variationShareTone(undefined)).toBe('text-muted')
  })
})

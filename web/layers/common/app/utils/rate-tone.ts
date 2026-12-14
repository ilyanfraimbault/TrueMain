/**
 * Tailwind text colours for the three champion rates, on the `--color-data-*`
 * axis (rose gold above average → neutral below it) the palette reserves for
 * measurements — always through those tokens, never a raw `text-rosegold-*`.
 * The two share a hex (`--color-data-good` is `rosegold-400`), and the
 * token is what keeps a future re-tint of the brand ramp from silently
 * re-tinting every measurement with it. Class strings are written out in full
 * so Tailwind's static scan generates them; a computed `text-data-${tone}`
 * would be invisible to it.
 *
 * Only the win rate rides the good↔bad axis. Pick and ban rate are *presence*,
 * not performance: a niche champion is not "bad" at being picked, so those two
 * use a one-sided ramp that fades to muted — and they
 * do not share a scale with each other either (see the constants below).
 *
 * A build variation's share of its category is a fourth scale, for the same
 * reason the third exists — see `variationShareTone` at the foot of the file.
 *
 * Every rate is toned from the percent the reader sees, not the raw ratio
 * (#2724): two cells both printed "53%" never get two tints, and a value
 * printed "50%" is never coloured. `digits` is the precision the caller
 * prints with — `formatPercentage`'s default, a whole percent, unless given.
 *
 * Below average, text steps to `text-dimmed` rather than the `--color-data-bad`
 * greys (#2721): those two steps sit under AA as text and stay for fills
 * (`MetricBar`), where 3:1 is the bar. Decisiveness lives on the good side only.
 */

/** Win rates inside ±this of 50% are noise, not an edge. */
export const WIN_RATE_EDGE = 0.01

/** Past this gap from 50%, the champion is not just ahead but out of the pack. */
export const WIN_RATE_DECISIVE = 0.03

/**
 * The reading `StatBlock` takes: where a value sits on the data axis, with no
 * class attached. `default` is "no such reading exists" — an unmeasured value —
 * and is distinct from `mid`, which is "measured, and it is average".
 */
export type RateBand = 'default' | 'good' | 'mid' | 'bad'

/** Tailwind class for below-average text — see the file header. */
export const BELOW_AVERAGE_TEXT = 'text-dimmed'

/**
 * A 0..1 ratio as the percent `formatPercentage(value, digits)` prints, as a
 * number (0.5349 → 53 at `digits` 0). Read through `toFixed` itself, so the
 * colour and the printed figure can never round apart.
 */
export function printedPercent(value: number, digits = 0): number {
  return Number((value * 100).toFixed(digits))
}

/**
 * Which side of the pack a win rate (0..1) is on. Symmetric around 50% — the
 * boundary value always belongs to the stronger band on both sides, so 51% and
 * 49% are equally emphatic.
 */
export function winRateBand(value: number | null | undefined, digits = 0): RateBand {
  if (value === null || value === undefined) return 'default'

  const delta = printedPercent(value, digits) - 50
  if (delta >= WIN_RATE_EDGE * 100) return 'good'
  if (delta <= -WIN_RATE_EDGE * 100) return 'bad'
  return 'mid'
}

/**
 * Colour for a win rate (0..1), or muted when there is nothing to colour. Same
 * bands as `winRateBand`, plus the dim step inside `WIN_RATE_DECISIVE` on the
 * good side — a rate that is ahead but not out of the pack should not shout as
 * loudly as one that is. Below average is one step, `BELOW_AVERAGE_TEXT`.
 */
export function winRateTone(value: number | null | undefined, digits = 0): string {
  const band = winRateBand(value, digits)
  if (band === 'default') return 'text-muted'
  if (band === 'mid') return 'text-data-mid'
  if (band === 'bad') return BELOW_AVERAGE_TEXT

  const decisive = printedPercent(value as number, digits) - 50 >= WIN_RATE_DECISIVE * 100
  return decisive ? 'text-data-good' : 'text-data-good-dim'
}

/**
 * Colour for a win rate printed raw but judged on its sample-shrunk value (the
 * directory: `winRate` is the figure, `shrunkWinRate` the call). The shrunk rate
 * decides how loud, never which side: the prior it is pulled toward is the
 * field's rate, not exactly 50%, so a printed "50%" could otherwise shrink to a
 * tinted 51%, or a printed "52%" to a dimmed 49%. Either way it reads as average.
 */
export function shrunkWinRateTone(printed: number | null | undefined, shrunk: number | null | undefined, digits = 0): string {
  const shown = winRateBand(printed, digits)
  if (shown === 'default') return 'text-muted'
  if (shown !== winRateBand(shrunk, digits)) return 'text-data-mid'
  return winRateTone(shrunk, digits)
}

/**
 * Pick and ban rate share a shape — "how present is this champion" — but not a
 * scale, so they get their own bands. Both are calibrated against the live
 * tier list rather than guessed, because a threshold no row ever crosses is a
 * colour that never appears.
 *
 * Pick rate's denominator is mains' games *at that lane*, split across every
 * champion row of the lane, so even the busiest champion's figure stays small.
 */
export const PICK_RATE_HIGH = 0.04
export const PICK_RATE_NOTABLE = 0.02

/**
 * Ban rate counts every observed match, so it runs an order of magnitude
 * higher. 5% is the part of the list anyone bothers to ban; 15% is a
 * champion the lobby regularly spends a ban slot on.
 */
export const BAN_RATE_HIGH = 0.15
export const BAN_RATE_NOTABLE = 0.05

function presenceTone(value: number | null | undefined, notable: number, high: number, digits: number): string {
  if (value === null || value === undefined) return 'text-muted'
  const printed = printedPercent(value, digits)
  if (printed >= high * 100) return 'text-data-good'
  if (printed >= notable * 100) return 'text-data-good-dim'
  return 'text-muted'
}

/**
 * Colour for a pick rate (0..1). One-sided on purpose: high presence gets the
 * accent end, everything else stays muted rather than being accused of being bad.
 */
export function pickRateTone(value: number | null | undefined, digits = 0): string {
  return presenceTone(value, PICK_RATE_NOTABLE, PICK_RATE_HIGH, digits)
}

/** Colour for a ban rate (0..1), on its own scale — see the constants above. */
export function banRateTone(value: number | null | undefined, digits = 0): string {
  return presenceTone(value, BAN_RATE_NOTABLE, BAN_RATE_HIGH, digits)
}

/**
 * A variation chip's percentage is a *share of a category*, not a champion's
 * presence in the meta, so it gets its own bands — the same reasoning that
 * already keeps pick and ban rate apart: they do not share a denominator.
 * `variationOptions` (`shared/utils/build.ts`) drops everything below 10% and
 * keeps at most three options, so a chip's value lives in [0.10, 1] with a
 * typical card reading something like 59 / 33 / 15. Run through
 * {@link pickRateTone}, whose top band is 4%, *every* one of those chips would
 * come out at the full accent — a colour that is always on encodes nothing.
 *
 * The ramp is therefore centred rather than one-sided: an ordinary share is
 * plain text, a shrinking one fades into the neutral, and only a genuine
 * majority takes the accent. White is the base because a share is not a verdict
 * — most of these numbers are simply "this is what people do".
 */

/** Past this share the option is not one of several, it is *the* choice. */
export const VARIATION_SHARE_DOMINANT = 0.55

/** Ahead of the field, but not the whole field. */
export const VARIATION_SHARE_LEADING = 0.35

/** Below this a surviving option is the tail of the card, not a real contender. */
export const VARIATION_SHARE_NICHE = 0.18

/**
 * Colour for one variation's share of its category (0..1). Four steps down the
 * existing axis — accent, dimmed accent, plain text, muted — so the ramp reads
 * as one gradient and never invents a colour outside the `--color-data-*`
 * tokens.
 */
export function variationShareTone(value: number | null | undefined): string {
  if (value === null || value === undefined) return 'text-muted'
  if (value >= VARIATION_SHARE_DOMINANT) return 'text-data-good'
  if (value >= VARIATION_SHARE_LEADING) return 'text-data-good-dim'
  if (value >= VARIATION_SHARE_NICHE) return 'text-default'
  return 'text-muted'
}

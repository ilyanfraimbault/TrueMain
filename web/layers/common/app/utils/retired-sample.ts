import { formatMatchDay } from '#common/utils/match-history'

/**
 * The tooltip shown next to a main whose games have aged out of retention.
 *
 * Kept separate from the component because the honesty of the wording is the
 * whole point: the figures are not wrong and not "not yet available" — they are
 * the last real measurement, and the only thing missing is the games behind
 * them. Saying "10 games" unqualified would let a profile promise a build the
 * champion page has nothing to show for.
 *
 * No date beside the count: the warning dot and this tooltip carry the
 * qualifier on their own, and the row's job is the count — an every-row date
 * on a card of five mains reads as clutter, not as candour.
 *
 * Returns null when there is no usable date, in which case the caller shows the
 * plain count with no marker at all — a tooltip saying "Last measured on
 * Invalid Date" would be worse than none.
 */
export function retiredSampleTooltip(
  measuredAtUtc: string | null | undefined,
  now: Date = new Date(),
): string | null {
  if (!measuredAtUtc) return null

  const day = formatMatchDay(measuredAtUtc, now)
  if (!day) return null

  return `Last measured on ${day}, games since aged out`
}
